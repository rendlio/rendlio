using System.Globalization;
using System.Text;

namespace Rendlio.Cli;

/// <summary>
/// The writer every line of this binary leaves through: whatever it is handed, what reaches the
/// stream is ASCII.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it exists.</b> A published apphost writes redirected stderr in the console's OEM code
/// page on Windows and UTF-8 on Linux (<c>docs/DEVELOPMENT.md</c> §6 row 5), so a non-ASCII
/// character reads correctly on one platform and as mojibake on the other. Until CLI-1 that was a
/// discipline — every string in this project was written in ASCII by hand and a census asserted it.
/// The FS-10 §6 summary broke the discipline's premise: most of what it prints comes out of the
/// compat report, whose <c>detail</c> strings and warning templates are the FS's own prose and
/// carry <c>§</c>, em dashes and quotation marks by the hundred, from a dozen modules this project
/// does not own. Folding on the way out is the only place that can hold for all of them.
/// </para>
/// <para>
/// <b>It is the ASCII fallback FS-10 §6 names</b> — "plain ASCII fallback when the console lacks
/// Unicode" — applied to the whole stream rather than to the summary's markers alone, because the
/// prose beside them comes from the same report and reaches the same console. Whether a console
/// lacks Unicode is measured rather than guessed (<see cref="SummaryGlyphs.For"/>), and
/// <see cref="RendlioCli"/> is where the answer is spent: a console that carries §6's glyphs is
/// written to without this wrapper at all. It stays the default for a host that has not measured,
/// and FS-10 <b>OPEN-2</b> still owns the Windows console question.
/// </para>
/// <para>
/// <b>What it does not touch.</b> Report files: they are written by
/// <see cref="Rendlio.Engine.OutputProtocol.WriteReportFile"/> straight to disk, never through a
/// writer, and their JSON escapes every non-ASCII character as <c>\uXXXX</c> already (FS-10 §7.1
/// rule 2) — so a report read back through <c>--report -</c> passes through this writer unchanged.
/// A sheet name is therefore exact in the report and folded in the summary beside it, which is the
/// right way round: the machine-readable artefact keeps the bytes, the human line keeps its
/// legibility on both platforms.
/// </para>
/// </remarks>
public sealed class AsciiWriter : TextWriter
{
    /// <summary>What an unmappable character becomes.</summary>
    public const char Replacement = '?';

    /// <summary>The last character of ASCII (<c>docs/DEVELOPMENT.md</c> §6 row 5).</summary>
    private const char LastAscii = (char)0x7F;

    /// <summary>The first character <see cref="Latin1"/> reads — <c>U+00C0</c>, <c>À</c>.</summary>
    private const char FirstLatin1 = (char)0x00C0;

    /// <summary>
    /// The ASCII reading of <c>U+00C0</c>–<c>U+00FF</c>, one entry per code point, in order.
    /// </summary>
    /// <remarks>
    /// Eight to a line, so a row is checkable against a Unicode chart by eye. Two entries are
    /// symbols rather than letters and are here for completeness — <c>×</c> and <c>÷</c> sit inside
    /// the range — although <see cref="Readings"/> answers the first before this table is reached.
    /// </remarks>
    private static readonly string[] Latin1 =
    [
        "A", "A", "A", "A", "A", "A", "AE", "C",
        "E", "E", "E", "E", "I", "I", "I", "I",
        "D", "N", "O", "O", "O", "O", "O", "x",
        "O", "U", "U", "U", "U", "Y", "TH", "ss",
        "a", "a", "a", "a", "a", "a", "ae", "c",
        "e", "e", "e", "e", "i", "i", "i", "i",
        "d", "n", "o", "o", "o", "o", "o", "/",
        "o", "u", "u", "u", "u", "y", "th", "y",
    ];

    /// <summary>
    /// The characters this repo's prose actually uses, and their ASCII readings.
    /// </summary>
    /// <remarks>
    /// Spelled out rather than derived, because each is a translation rather than a fold:
    /// <c>§</c> is the word "section" in an FS citation and nothing a normaliser would produce.
    /// Everything not here falls to <see cref="Latin1"/>, so an accented letter keeps its letter,
    /// and only a character outside both becomes <see cref="Replacement"/>.
    /// </remarks>
    private static readonly Dictionary<char, string> Readings = new()
    {
        ['§'] = "section ",  // §
        ['—'] = "-",         // em dash
        ['–'] = "-",         // en dash
        ['‘'] = "'",         // left single quote
        ['’'] = "'",         // right single quote
        ['“'] = "\"",        // left double quote
        ['”'] = "\"",        // right double quote
        ['…'] = "...",       // ellipsis
        ['→'] = "->",        // right arrow
        ['·'] = ".",         // middle dot — below Latin1's range, so it needs a row of its own
        ['°'] = " degrees",  // degree sign — below Latin1's range too
        ['×'] = "x",         // multiplication sign
        ['−'] = "-",         // minus sign
        ['≤'] = "<=",        // less-than or equal
        ['≥'] = ">=",        // greater-than or equal
        [' '] = " ",         // no-break space
        ['✓'] = "ok",        // check mark
        ['✘'] = "x",         // ballot X
        ['⚠'] = "!",         // warning sign
    };

    private readonly TextWriter _inner;

    /// <summary>Wraps a writer.</summary>
    /// <param name="inner">Where the folded text goes. Not disposed by this writer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is null.</exception>
    public AsciiWriter(TextWriter inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc/>
    public override Encoding Encoding => Encoding.ASCII;

    /// <summary>
    /// The ASCII reading of a string: <see cref="Readings"/>, then <see cref="Latin1"/>, then
    /// <see cref="Replacement"/> for anything left.
    /// </summary>
    /// <param name="text">The text to fold.</param>
    /// <returns>The same text, ASCII only.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (IsAscii(text))
        {
            return text;
        }

        var folded = new StringBuilder(text.Length);
        foreach (char character in text)
        {
            if (character <= LastAscii)
            {
                folded.Append(character);
            }
            else if (Readings.TryGetValue(character, out string? reading))
            {
                folded.Append(reading);
            }
            else
            {
                folded.Append(Latin1Reading(character));
            }
        }

        return folded.ToString();
    }

    /// <inheritdoc/>
    public override void Write(char value) => _inner.Write(Fold(value.ToString()));

    /// <inheritdoc/>
    public override void Write(string? value)
    {
        if (value is not null)
        {
            _inner.Write(Fold(value));
        }
    }

    /// <inheritdoc/>
    public override void WriteLine() => _inner.WriteLine();

    /// <inheritdoc/>
    public override void WriteLine(string? value) => _inner.WriteLine(value is null ? null : Fold(value));

    /// <inheritdoc/>
    public override void Flush() => _inner.Flush();

    private static bool IsAscii(string text)
    {
        foreach (char character in text)
        {
            if (character > LastAscii)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// One character's ASCII reading, from the fixed Latin-1 Supplement table — or
    /// <see cref="Replacement"/> for a character outside it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A table and <b>not</b> <see cref="string.Normalize(NormalizationForm)"/>. Two reasons, and
    /// the first is fatal on its own: <c>Directory.Build.props</c> sets
    /// <c>InvariantGlobalization</c>, under which normalisation is a no-op, so decomposition would
    /// return <c>é</c> unchanged and every accented letter would become <see cref="Replacement"/>
    /// here — silently, and only in a published build. The second is the reason that setting
    /// exists: normalisation is backed by the host's ICU build, which differs between machines
    /// (<c>docs/DEVELOPMENT.md</c> §6 row 3), and a diagnostic line that read differently on two
    /// hosts is what this whole type prevents.
    /// </para>
    /// <para>
    /// The range is deliberately Latin-1 and stops there: it covers the accented letters a sheet
    /// name in a Western European workbook actually carries, at 64 entries that can be read and
    /// checked by eye. A name outside it — Latin Extended-A, Cyrillic, CJK — reads as
    /// <see cref="Replacement"/> in the summary and is exact in the report beside it, which is the
    /// right way round for a line whose job is to fit on one screen.
    /// </para>
    /// </remarks>
    private static string Latin1Reading(char character)
    {
        int offset = character - FirstLatin1;
        return offset >= 0 && offset < Latin1.Length
            ? Latin1[offset]
            : Replacement.ToString(CultureInfo.InvariantCulture);
    }
}
