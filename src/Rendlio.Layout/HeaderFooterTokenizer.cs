using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §11.1's tokenizer: one header or footer string in, three section token streams out, with
/// every lenient reading the section allows reported at the moment it is taken.
/// </summary>
/// <remarks>
/// <para>
/// <b>Single pass, case-insensitive on the code letter</b> — §11.1's own two framing words. The
/// string is walked once; an <c>&amp;</c> starts an escape and the character after it decides which
/// of the nine rules applies. Nothing is re-scanned and nothing is normalised first: FS-06 §6.1's
/// character filtering happens at shaping, over the literal text this produces, and the tokenizer
/// sees the string exactly as <c>Rendlio.Ooxml</c> read it.
/// </para>
/// <para>
/// <b>What is reported here.</b> §11.2's <c>&amp;Z</c> alone (W3020, <c>F-LAY-hf-path</c>
/// <c>unsupported</c>): this pass is where it is decided that nothing prints for it. The caller tokenises
/// a string once per sheet and per variant it selects, so the entry is raised once per occurrence in a
/// string that is used, never once per page. Every other rule does what Excel does with the same
/// characters, a <c>&amp;K</c> that names no colour included, so none of them owes an entry; what
/// becomes of a <c>&amp;G</c> is known to who draws the picture.
/// </para>
/// <para>
/// <b>The edges §11.1 does not word</b> are read as follows, and recorded as FS-03 <b>OPEN-37</b>
/// rather than settled here: an <c>&amp;"…"</c> with no comma names a family and no style, which
/// rule 3's "unknown style string → Regular" covers; an <c>&amp;"…"</c> with no closing quote is
/// rule 8's <c>&amp;x</c> with <c>x = "</c>; an empty family — <c>&amp;",Bold"</c> — is the default
/// family, since a request with no family is one FS-06 §1 refuses outright; and a trailing lone
/// <c>&amp;</c> is dropped, rule 8 with no <c>x</c> to keep.
/// </para>
/// </remarks>
internal static class HeaderFooterTokenizer
{
    /// <summary>§11.1 rule 4's lower clamp.</summary>
    internal const int MinSizePt = 1;

    /// <summary>§11.1 rule 4's upper clamp.</summary>
    internal const int MaxSizePt = 409;

    /// <summary>The most digits §11.1 rule 4 reads: three.</summary>
    private const int MaxSizeDigits = 3;

    /// <summary>How many characters an <c>&amp;K</c> form is, in both spellings rule 6 names.</summary>
    private const int ColorFormLength = 6;

    /// <summary>The theme's twelve colours; Excel reads a number beyond them as the first (rule 6).</summary>
    private const int ThemeColorCount = 12;

    /// <summary>The largest tint; Excel reads one beyond it as none (rule 6).</summary>
    private const int MaxTintPercent = 100;

    /// <summary>The detail beside an <c>F-LAY-hf-path</c> <c>unsupported</c> occurrence for W3020.</summary>
    internal const string PathFieldDetail =
        "The &Z field, the folder of the workbook, prints nothing here.";

    /// <summary>Tokenises one header or footer string (FS-03 §11.1).</summary>
    /// <param name="text">The string, verbatim from <see cref="HeaderFooterSpec"/>.</param>
    /// <param name="report">The run accumulator, written to at each lenient decision.</param>
    /// <param name="location">The sheet the string belongs to.</param>
    /// <returns>The three section streams.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal static TokenizedHeaderFooter Tokenize(string text, ReportBuilder report, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(location);

        if (text.Length == 0)
        {
            return TokenizedHeaderFooter.Empty;
        }

        var state = new TokenizerState();
        int at = 0;
        while (at < text.Length)
        {
            char c = text[at];
            if (c is '\n' or '\r')
            {
                // Rule 9: a literal LF or CR inside a section is a line break, and the two together are two.
                state.Add(HeaderFooterLineBreakToken.Instance);
                at++;
                continue;
            }

            if (c != '&')
            {
                state.Append(c);
                at++;
                continue;
            }

            if (at + 1 >= text.Length)
            {
                // A trailing lone ampersand: rule 8 with nothing to keep (OPEN-37).
                break;
            }

            char code = text[at + 1];
            switch (char.ToUpperInvariant(code))
            {
                case '&':
                    // Rule 2.
                    state.Append('&');
                    at += 2;
                    break;

                case 'L':
                    state.Switch(HeaderFooterSection.Left);
                    at += 2;
                    break;

                case 'C':
                    state.Switch(HeaderFooterSection.Center);
                    at += 2;
                    break;

                case 'R':
                    state.Switch(HeaderFooterSection.Right);
                    at += 2;
                    break;

                case '"':
                    at = FontChange(text, at, state);
                    break;

                case 'B':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.Bold));
                    at += 2;
                    break;

                case 'I':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.Italic));
                    at += 2;
                    break;

                case 'U':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.Underline));
                    at += 2;
                    break;

                case 'E':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.DoubleUnderline));
                    at += 2;
                    break;

                case 'S':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.Strikethrough));
                    at += 2;
                    break;

                case 'X':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.Superscript));
                    at += 2;
                    break;

                case 'Y':
                    state.Add(new HeaderFooterToggleToken(HeaderFooterToggle.Subscript));
                    at += 2;
                    break;

                case 'K':
                    at = Color(text, at, state);
                    break;

                case 'P':
                    at = PageNumber(text, at, state);
                    break;

                case 'N':
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.PageCount));
                    at += 2;
                    break;

                case 'D':
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.Date));
                    at += 2;
                    break;

                case 'T':
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.Time));
                    at += 2;
                    break;

                case 'F':
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.FileName));
                    at += 2;
                    break;

                case 'A':
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.SheetName));
                    at += 2;
                    break;

                case 'Z':
                    // §11.2: M4. The token is kept so the stream is faithful to the string; the
                    // expander renders it empty, and the deviation is recorded here, once per
                    // occurrence in a string the sheet uses.
                    report.Warn(
                        LayoutWarnings.PathFieldEmpty,
                        LayoutWarnings.Severity(LayoutWarnings.PathFieldEmpty),
                        [],
                        location);
                    report.Add(Features.F_LAY_HfPath, FeatureStatus.Unsupported, location, PathFieldDetail);
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.Path));
                    at += 2;
                    break;

                case 'G':
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.Picture));
                    at += 2;
                    break;

                default:
                    if (char.IsAsciiDigit(code))
                    {
                        at = Size(text, at, state);
                        break;
                    }

                    // Rule 8: any other &x drops the ampersand and keeps x. Skipping only the
                    // ampersand lets the loop read x as an ordinary character — so an escaped LF is
                    // still a line break, and nothing here has to know what x is.
                    at++;
                    break;
            }
        }

        return state.Finish();
    }

    /// <summary>Rule 3: <c>&amp;"Family,Style"</c>, or rule 8 when the quote never closes.</summary>
    private static int FontChange(string text, int at, TokenizerState state)
    {
        int open = at + 2;
        int close = text.IndexOf('"', open);
        if (close < 0)
        {
            // No closing quote: rule 8 with x = ", the quote kept as text (OPEN-37).
            state.Append('"');
            return at + 2;
        }

        string spec = text[open..close];
        int comma = spec.IndexOf(',', StringComparison.Ordinal);
        string family = comma < 0 ? spec : spec[..comma];
        string style = comma < 0 ? string.Empty : spec[(comma + 1)..];

        // An empty or blank family is the default one, because a request with no family is not one
        // FS-06 §1 accepts (OPEN-37). "-" and "+" stand for the theme's and are resolved after this.
        string? resolvedFamily = string.IsNullOrWhiteSpace(family) ? null : family;
        (bool bold, bool italic) = Style(style.Trim());

        state.Add(new HeaderFooterFontToken(resolvedFamily, bold, italic));
        return close + 1;
    }

    /// <summary>Rule 3's four styles; anything else — including no style at all — is Regular.</summary>
    private static (bool Bold, bool Italic) Style(string style)
    {
        if (string.Equals(style, "Bold", StringComparison.OrdinalIgnoreCase))
        {
            return (true, false);
        }

        if (string.Equals(style, "Italic", StringComparison.OrdinalIgnoreCase))
        {
            return (false, true);
        }

        if (string.Equals(style, "Bold Italic", StringComparison.OrdinalIgnoreCase))
        {
            return (true, true);
        }

        return (false, false);
    }

    /// <summary>Rule 4: <c>&amp;</c> + one to three digits, greedy, clamped to 1–409.</summary>
    private static int Size(string text, int at, TokenizerState state)
    {
        int start = at + 1;
        int end = start;
        while (end < text.Length && end - start < MaxSizeDigits && char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        int size = int.Parse(text.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture);
        state.Add(new HeaderFooterSizeToken(Math.Clamp(size, MinSizePt, MaxSizePt)));
        return end;
    }

    /// <summary>
    /// Rule 6: a theme colour, a colour of six letters and digits, or, for anything else, the code alone
    /// is dropped and what follows it is text.
    /// </summary>
    private static int Color(string text, int at, TokenizerState state)
    {
        int start = at + 2;
        ReadOnlySpan<char> rest = text.AsSpan(start);
        if (rest.Length < ColorFormLength)
        {
            // Too near the end of the string for a colour: Excel goes back to black and prints the rest.
            state.Add(new HeaderFooterColorToken(HeaderFooterComposer.DefaultColor));
            return start;
        }

        ReadOnlySpan<char> form = rest[..ColorFormLength];
        if (IsThemeForm(form))
        {
            int theme = int.Parse(form[..2], NumberStyles.None, CultureInfo.InvariantCulture);
            int tint = int.Parse(form[3..], NumberStyles.None, CultureInfo.InvariantCulture);
            state.Add(new HeaderFooterThemeColorToken(
                theme < ThemeColorCount ? theme : 0,
                tint > MaxTintPercent ? 0 : form[2] == '-' ? -tint : tint));
            return start + ColorFormLength;
        }

        if (IsLettersAndDigits(form))
        {
            state.Add(new HeaderFooterColorToken(Rgba.FromRgb(Channel(form, 0), Channel(form, 2), Channel(form, 4))));
            return start + ColorFormLength;
        }

        return start;
    }

    /// <summary><c>04-024</c>: two digits, a sign, three digits.</summary>
    private static bool IsThemeForm(ReadOnlySpan<char> form) =>
        char.IsAsciiDigit(form[0])
        && char.IsAsciiDigit(form[1])
        && form[2] is '+' or '-'
        && char.IsAsciiDigit(form[3])
        && char.IsAsciiDigit(form[4])
        && char.IsAsciiDigit(form[5]);

    private static bool IsLettersAndDigits(ReadOnlySpan<char> form)
    {
        foreach (char c in form)
        {
            if (!char.IsLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Two characters as Excel reads them: hexadecimal, and letters past F by the same rule.</summary>
    private static byte Channel(ReadOnlySpan<char> form, int at) =>
        unchecked((byte)((Digit(form[at]) << 4) | Digit(form[at + 1])));

    private static int Digit(char c) => char.IsAsciiDigit(c) ? c - '0' : c - 'A' + 10;

    /// <summary>§11.2: <c>&amp;P</c>, and <c>&amp;P+n</c>/<c>&amp;P-n</c> with the digits read greedily.</summary>
    private static int PageNumber(string text, int at, TokenizerState state)
    {
        int next = at + 2;
        if (next + 1 < text.Length && (text[next] == '+' || text[next] == '-') && char.IsAsciiDigit(text[next + 1]))
        {
            int start = next + 1;
            int end = start;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            // Greedy digits can outrun an int; the magnitude is capped rather than wrapped, so an
            // absurd offset stays absurd and deterministic instead of becoming a random sign.
            int magnitude = int.TryParse(text.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : int.MaxValue;
            state.Add(new HeaderFooterFieldToken(HeaderFooterField.PageNumber, text[next] == '-' ? -magnitude : magnitude));
            return end;
        }

        state.Add(new HeaderFooterFieldToken(HeaderFooterField.PageNumber));
        return next;
    }

    /// <summary>The pass's state: three streams, the current one, and the literal run being built.</summary>
    private sealed class TokenizerState
    {
        private readonly List<HeaderFooterToken> _left = [];
        private readonly List<HeaderFooterToken> _center = [];
        private readonly List<HeaderFooterToken> _right = [];
        private readonly List<HeaderFooterSection> _order = [];
        private readonly StringBuilder _pending = new();
        private HeaderFooterSection _section = HeaderFooterSection.Center;

        internal void Append(char c) => _pending.Append(c);

        internal void Add(HeaderFooterToken token)
        {
            Flush();
            Put(token);
        }

        internal void Switch(HeaderFooterSection section)
        {
            Flush();
            _section = section;
        }

        internal TokenizedHeaderFooter Finish()
        {
            Flush();
            return new TokenizedHeaderFooter(_left, _center, _right) { Order = _order };
        }

        private List<HeaderFooterToken> Current => _section switch
        {
            HeaderFooterSection.Left => _left,
            HeaderFooterSection.Right => _right,
            _ => _center,
        };

        private void Flush()
        {
            if (_pending.Length == 0)
            {
                return;
            }

            Put(new HeaderFooterTextToken(_pending.ToString()));
            _pending.Clear();
        }

        private void Put(HeaderFooterToken token)
        {
            Current.Add(token);
            if (token.Writes && !_order.Contains(_section))
            {
                _order.Add(_section);
            }
        }
    }
}
