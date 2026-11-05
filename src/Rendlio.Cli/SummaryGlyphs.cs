using System.Text;

namespace Rendlio.Cli;

/// <summary>
/// The five glyphs FS-10 §6 writes its summary with, in the two forms §6 admits: its own
/// <c>→ ~ ✘ ⚠ ·</c>, and the "plain ASCII fallback when the console lacks Unicode".
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the pair is a value rather than a branch.</b> §6 states one block and two renderings of
/// it, so the block is written once and the glyphs are handed in — which is what lets a unit test
/// byte-compare the ASCII form against §6's own shape without a console anywhere near it, and lets
/// the Unicode form be asserted from the same report through the same renderer.
/// </para>
/// <para>
/// <b>Which form a run picks is measured, not assumed</b> (<see cref="For"/>): the encoding stderr
/// will actually be written in has to round-trip every one of the five, or the fallback is taken.
/// That is the only honest test available, because the failure it guards against is not "the
/// console is old" but "these particular code points do not survive this particular code page".
/// FS-10 <b>OPEN-2</b> — "Windows console Unicode summary details", discovery task "test on Windows
/// Terminal + legacy conhost during M1 hardening" — stays open and is not resolved here; this is
/// the documented degrade it asks to be shipped meanwhile.
/// </para>
/// <para>
/// <b>Measured in this repo (RE-281), and the reason the fallback is the common case.</b> A
/// published apphost writes redirected stderr in the console's OEM code page on Windows, so
/// <c>→</c> and <c>·</c> reach a redirected consumer as <c>U+FFFD</c>. Every one of the five is
/// tested rather than a sampled one, and that catches exactly this: code page 437 carries <c>→</c>
/// (0x1A) and <c>·</c> (0xFA) and carries neither <c>✘</c> nor <c>⚠</c>, so a test of the arrow
/// alone would admit a console that then mangles two of the three finding markers.
/// </para>
/// </remarks>
public sealed record SummaryGlyphs
{
    private SummaryGlyphs(
        string arrow,
        string approximated,
        string unsupported,
        string attention,
        string separator,
        string rendered,
        bool isUnicode)
    {
        Arrow = arrow;
        Approximated = approximated;
        Unsupported = unsupported;
        Attention = attention;
        Separator = separator;
        Rendered = rendered;
        IsUnicode = isUnicode;
    }

    /// <summary>FS-10 §6's own glyphs, for a console that carries them.</summary>
    public static SummaryGlyphs Unicode { get; } = new(
        arrow: "→",          // →
        approximated: "~",
        unsupported: "✘",    // ✘
        attention: "⚠",      // ⚠
        separator: "·",      // ·
        rendered: "✓",       // ✓ — not one of §6's five; see the property
        isUnicode: true);

    /// <summary>
    /// §6's "plain ASCII fallback", and the form every redirected consumer on Windows actually
    /// sees.
    /// </summary>
    /// <remarks>
    /// The readings are the ones the glyphs themselves suggest, and they are
    /// <see cref="AsciiWriter"/>'s for the three it already folds — <c>→</c> to <c>-&gt;</c>,
    /// <c>✘</c> to <c>x</c>, <c>⚠</c> to <c>!</c> — so a line that reaches the fold and a line
    /// rendered in this form read identically rather than differing by a character nobody chose.
    /// <c>·</c> is the exception and is deliberate: a middle dot separates three clauses on §6's
    /// last line, and <c>|</c> is the ASCII separator a reader parses at a glance where <c>.</c>
    /// would run into the file names on either side of it.
    /// </remarks>
    public static SummaryGlyphs Ascii { get; } = new(
        arrow: "->",
        approximated: "~",
        unsupported: "x",
        attention: "!",
        separator: "|",
        rendered: "ok",
        isUnicode: false);

    /// <summary>§6's <c>→</c>: what a conversion produced, and a font substitution's replacement.</summary>
    public string Arrow { get; }

    /// <summary>§6's <c>~</c>: an approximated finding.</summary>
    public string Approximated { get; }

    /// <summary>§6's <c>✘</c>: an unsupported finding.</summary>
    public string Unsupported { get; }

    /// <summary>§6's <c>⚠</c>: the fonts line, and the warnings beside it.</summary>
    public string Attention { get; }

    /// <summary>§6's <c>·</c>: the separator of the last line's three clauses.</summary>
    public string Separator { get; }

    /// <summary>
    /// A <c>rendered</c> entry, which a <c>diagnose</c> lists and a <c>convert</c> never can
    /// (FS-09 §3).
    /// </summary>
    /// <remarks>
    /// <b>The one glyph here that FS-10 §6 does not print</b>, and deliberately so: §6's example
    /// block is a conversion's and enumerates three line kinds, none of them this one, while
    /// stating no rule for a diagnose at all. FS-10 <b>OPEN-14</b> (d) carries that gap and records
    /// this as the documented fallback. The readings follow <see cref="AsciiWriter"/>'s existing
    /// entry for <c>✓</c> — <c>ok</c> — for the reason <see cref="Ascii"/> gives, so a line that
    /// reaches the fold and a line rendered in the ASCII form still read identically.
    /// </remarks>
    public string Rendered { get; }

    /// <summary>
    /// Whether this is §6's own form. False for the fallback, which is also the answer to "may the
    /// diagnostics stream carry non-ASCII at all": <see cref="RendlioCli"/> wraps the stream in
    /// <see cref="AsciiWriter"/> exactly when this is false.
    /// </summary>
    public bool IsUnicode { get; }

    /// <summary>
    /// The form an encoding can carry: <see cref="Unicode"/> when every one of the five survives a
    /// round trip through it, and <see cref="Ascii"/> otherwise.
    /// </summary>
    /// <param name="encoding">
    /// The encoding stderr will be written in, or <see langword="null"/> when the host cannot say —
    /// which takes the fallback, because §6's fallback is what a console that cannot answer gets.
    /// </param>
    /// <returns>The glyph set to render with.</returns>
    /// <remarks>
    /// A round trip and not a code-page number: the question is whether these five code points
    /// survive, and an encoding answers that about itself far more reliably than a list of code
    /// pages this file would have to keep. An encoder that cannot represent a character emits its
    /// fallback — <c>?</c> for the code pages, <c>U+FFFD</c> on decode — so the comparison catches
    /// it without needing an encoder-exception policy that would differ per encoding.
    /// </remarks>
    public static SummaryGlyphs For(Encoding? encoding)
    {
        if (encoding is null)
        {
            return Ascii;
        }

        // Every glyph the Unicode form can emit, not only §6's five: `Rendered` reaches a diagnose's
        // stderr exactly as the others do, so a console that cannot carry it has not earned this
        // form either.
        foreach (string glyph in new[]
        {
            Unicode.Arrow,
            Unicode.Approximated,
            Unicode.Unsupported,
            Unicode.Attention,
            Unicode.Separator,
            Unicode.Rendered,
        })
        {
            if (!RoundTrips(encoding, glyph))
            {
                return Ascii;
            }
        }

        return Unicode;
    }

    private static bool RoundTrips(Encoding encoding, string glyph)
    {
        try
        {
            return string.Equals(encoding.GetString(encoding.GetBytes(glyph)), glyph, StringComparison.Ordinal);
        }
        catch (EncoderFallbackException)
        {
            // An encoding configured to throw rather than substitute. The answer is the same one
            // the substituting encodings give by failing the comparison: it cannot carry the glyph.
            return false;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
