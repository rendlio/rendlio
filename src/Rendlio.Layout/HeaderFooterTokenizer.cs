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
/// <b>What is reported here, and why here.</b> Three of the nine rules deviate from faithful
/// rendering, and each deviation is decided in this pass, so each is written to the report in this
/// pass (FS-00 §3 R2): rule 6's unparseable <c>&amp;K</c> form (W3019, <c>F-LAY-hf</c>
/// <c>approximated</c>), §11.2's <c>&amp;Z</c> (W3020, <c>F-LAY-hf-path</c> <c>unsupported</c>) and
/// §11.2's <c>&amp;G</c> (W3008, <c>F-LAY-hf-picture</c> <c>unsupported</c>). Rule 8's lenient
/// <c>&amp;x</c> is <em>not</em> reported: §11.1 states it as the grammar's own rule ("lenient,
/// matches observed Excel tolerance"), so dropping the ampersand is faithful rendering and the
/// W3xxx table has no code for it. The cadence follows from where the call sits: the caller
/// tokenises a string once per sheet and per variant it selects, so each entry is raised once per
/// occurrence in a string that is actually used, never once per page.
/// </para>
/// <para>
/// <b>The edges §11.1 does not word</b> are read as follows, and recorded as FS-03 <b>OPEN-34</b>
/// rather than settled here: an <c>&amp;"…"</c> with no comma names a family and no style, which
/// rule 3's "unknown style string → Regular" covers; an <c>&amp;"…"</c> with no closing quote is
/// rule 8's <c>&amp;x</c> with <c>x = "</c>; an empty family — <c>&amp;",Bold"</c> — is the default
/// family, since a request with no family is one FS-06 §1 refuses outright; a trailing lone
/// <c>&amp;</c> is dropped, rule 8 with no <c>x</c> to keep; and an unparseable <c>&amp;K</c>'s
/// literal is the ampersand's next six characters at most, stopping at the next <c>&amp;</c> or
/// line break — six because both forms rule 6 names are six characters long, and stopping at the
/// next escape so that the literal cannot swallow a field code that follows it.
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

    /// <summary>The detail beside an <c>F-LAY-hf</c> <c>approximated</c> occurrence for W3019.</summary>
    internal const string UnparseableSequenceDetail =
        "A header/footer &K colour sequence is neither six hex digits nor a theme form FS-03 OPEN-14 "
        + "has closed; it is rendered as literal text without its ampersand (FS-03 §11.1 rule 6).";

    /// <summary>The detail beside an <c>F-LAY-hf-path</c> <c>unsupported</c> occurrence for W3020.</summary>
    internal const string PathFieldDetail =
        "The &Z file-path field is M4; it expands to nothing until then (FS-03 §11.2).";

    /// <summary>The detail beside an <c>F-LAY-hf-picture</c> <c>unsupported</c> occurrence for W3008.</summary>
    internal const string PictureFieldDetail =
        "The &G header/footer picture (legacyDrawingHF) is M4; nothing is drawn for it until then "
        + "(FS-03 §11.2).";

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
            if (c == '\n')
            {
                // Rule 9: a literal LF inside a section is a line break.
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
                // A trailing lone ampersand: rule 8 with nothing to keep (OPEN-34).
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
                    at = Color(text, at, state, report, location);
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
                    Warn(report, LayoutWarnings.PathFieldEmpty, [], location);
                    report.Add(Features.F_LAY_HfPath, FeatureStatus.Unsupported, location, PathFieldDetail);
                    state.Add(new HeaderFooterFieldToken(HeaderFooterField.Path));
                    at += 2;
                    break;

                case 'G':
                    Warn(report, LayoutWarnings.HeaderFooterPictureNotRendered, [], location);
                    report.Add(Features.F_LAY_HfPicture, FeatureStatus.Unsupported, location, PictureFieldDetail);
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
            // No closing quote: rule 8 with x = ", the quote kept as text (OPEN-34).
            state.Append('"');
            return at + 2;
        }

        string spec = text[open..close];
        int comma = spec.IndexOf(',', StringComparison.Ordinal);
        string family = comma < 0 ? spec : spec[..comma];
        string style = comma < 0 ? string.Empty : spec[(comma + 1)..];

        // "-" means the default family (rule 3); an empty or blank family is read the same way,
        // because a request with no family is not one FS-06 §1 accepts (OPEN-34).
        string? resolvedFamily = string.IsNullOrWhiteSpace(family) || family == "-" ? null : family;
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
    /// Rule 6: <c>&amp;K</c> + six hex digits is a colour; anything else is rendered literally minus
    /// the ampersand, with W3019 (OPEN-14's fallback).
    /// </summary>
    private static int Color(string text, int at, TokenizerState state, ReportBuilder report, ReportLocation location)
    {
        int start = at + 2;
        if (start + ColorFormLength <= text.Length && IsHex(text.AsSpan(start, ColorFormLength)))
        {
            uint rgb = uint.Parse(text.AsSpan(start, ColorFormLength), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            state.Add(new HeaderFooterColorToken(Rgba.FromRgb(rgb)));
            return start + ColorFormLength;
        }

        // The sequence the warning quotes: the ampersand, the K, and at most six characters after
        // them, stopping short of the next escape or line break so the literal cannot swallow a
        // field code that happens to follow (OPEN-34).
        int end = start;
        while (end < text.Length && end - start < ColorFormLength && text[end] != '&' && text[end] != '\n')
        {
            end++;
        }

        string sequence = text[at..end];
        Warn(report, LayoutWarnings.UnparseableHeaderFooterSequence, [sequence], location);
        report.Add(Features.F_LAY_Hf, FeatureStatus.Approximated, location, UnparseableSequenceDetail);

        // "rendered as literal text minus the &".
        state.Append(sequence.AsSpan(1));
        return end;
    }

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

    private static bool IsHex(ReadOnlySpan<char> span)
    {
        foreach (char c in span)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static void Warn(ReportBuilder report, string code, IReadOnlyList<object?> args, ReportLocation location) =>
        report.Warn(code, LayoutWarnings.Severity(code), args, location);

    /// <summary>The pass's state: three streams, the current one, and the literal run being built.</summary>
    private sealed class TokenizerState
    {
        private readonly List<HeaderFooterToken> _left = [];
        private readonly List<HeaderFooterToken> _center = [];
        private readonly List<HeaderFooterToken> _right = [];
        private readonly StringBuilder _pending = new();
        private HeaderFooterSection _section = HeaderFooterSection.Center;

        internal void Append(char c) => _pending.Append(c);

        internal void Append(ReadOnlySpan<char> text) => _pending.Append(text);

        internal void Add(HeaderFooterToken token)
        {
            Flush();
            Current.Add(token);
        }

        internal void Switch(HeaderFooterSection section)
        {
            Flush();
            _section = section;
        }

        internal TokenizedHeaderFooter Finish()
        {
            Flush();
            return new TokenizedHeaderFooter(_left, _center, _right);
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

            Current.Add(new HeaderFooterTextToken(_pending.ToString()));
            _pending.Clear();
        }
    }
}
