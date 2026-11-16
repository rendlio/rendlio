using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The XMP packet PdfSharp assembles at save time, corrected where the DocInfo strings it echoed
/// into it are not spelled as XML text.
/// </summary>
/// <remarks>
/// <para>
/// <b>The defect this type exists for, measured rather than inferred.</b> PdfSharp 6.2 writes every
/// DocInfo string into the packet <em>raw</em>: <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> arrive
/// byte-for-byte, so <c>document.Info.Title = "Profit &amp; Loss"</c> saves a packet whose
/// <c>dc:title</c> reads <c>…&gt;Profit &amp; Loss&lt;/rdf:li&gt;</c> and is not well-formed XML.
/// FS-07 §9 makes <c>/Title</c> caller-controlled — <c>IrMeta.Title</c> verbatim or the input
/// filename stem — so <c>Profit &amp; Loss.xlsx</c> is an ordinary input rather than an adversarial
/// one, and the packet of every such document would fail an XMP consumer's parse and, under
/// ISO 19005-2 §6.6.2, a veraPDF run against FS-07 §7 row 1. ADR-001 Addendum A §A.4's closing note
/// carries the measurement; RE-943 is the change that answered it.
/// </para>
/// <para>
/// <b>What is escaped, and why <c>"</c> and <c>'</c> are not.</b> The five echoes below are text
/// content, not attribute values — the language tag <c>xml:lang="x-default"</c> is PdfSharp's own
/// and holds nothing of ours — so XML 1.0 §2.4 requires escaping <c>&amp;</c> and <c>&lt;</c> only.
/// <c>&gt;</c> is escaped with them because it has to be escaped in a <c>]]&gt;</c> sequence and a
/// rule with an exception is a rule that gets the exception wrong; a quote or an apostrophe needs
/// nothing and is left alone, which keeps the correction to the three characters the measurement
/// found. Non-ASCII text needs nothing either: the packet is UTF-8 and arrives that way
/// (<c>Fs07InvarianceTests.A_title_outside_ASCII_reproduces_and_reaches_the_packet_as_UTF_8</c>).
/// </para>
/// <para>
/// <b>Each value is located by its element's own opening text and verified against the string this
/// front handed to DocInfo</b> — never by searching for the closing tag, which the value itself may
/// spell. Measured: a title of <c>&lt;/rdf:li&gt;&lt;/rdf:Alt&gt;&lt;/dc:title&gt;</c> comes out as
/// its element's opening text followed by exactly those characters, so a reader that took the first
/// closing tag would measure the value empty and escape nothing. The walk is left to right over the
/// packet with a cursor, so a value that spells a <em>later</em> element's opening text cannot be
/// mistaken for it either: by the time that anchor is searched for, the cursor is already past the
/// value that spelled it.
/// </para>
/// <para>
/// <b>An already-escaped value is accepted and left alone.</b> The day PdfSharp starts escaping,
/// the raw value is no longer at the anchor and the escaped one is — so that packet is correct
/// already and passes through untouched, while a packet holding neither is refused rather than
/// half-corrected. <c>PdfSharpEmitter.XmpStringsEscaped</c> is the hook that tells the two apart, so
/// a suite can measure which case it is in rather than inferring it.
/// </para>
/// <para>
/// <b><c>pdf:Producer</c> is not in the table, and that is stated rather than overlooked.</b> The
/// packet's Producer text is PdfSharp's own composition around ours —
/// <c>PDFsharp 6.2.0 (Original: Rendlio Sheets 0.0.0)</c>, ADR-001 Addendum A arm 4 — so it is not a
/// string this front wrote and cannot be verified against one without modelling that wrapping, which
/// arm 7 records as a trap. FS-07 §9 fixes <c>Producer</c> to the product name followed by a
/// semantic version — <c>Rendlio Sheets 1.0.0</c> is the shape §9 gives — and no semantic version
/// carries one of the three characters, so <c>PdfSharpEmitter.BeginDoc</c> refuses a Producer that
/// does instead: that refusal cannot fire for a document this engine produces, and it is diagnosable
/// where a malformed packet is not. Taking the entry back is the criterion-1 owner's, together with
/// the <c>/Producer</c> rewrite and the missing <c>pdfaid</c> that live on the same object (§A.5).
/// </para>
/// <para>
/// <b>The Title guard beside it is a different case: it <em>is</em> reachable.</b> FS-07 §9's rule 2
/// takes the input file's name stem and a POSIX filename admits every byte but <c>/</c> and NUL, so
/// a stem carrying a character XML text content cannot hold reaches
/// <see cref="FirstCharacterXmlTextCannotHold"/> from an ordinary input — and refusing at this seam
/// relocates the obligation upstream rather than discharging it, because FS-07 §1 reaches no
/// <c>ReportBuilder</c>. FS-07 <b>OPEN-16</b> owns the upstream choice; §9's paragraph on the two
/// refusals' unequal reachability is where the difference is stated, and this note is here so the
/// Producer sentence above is not read as covering both.
/// </para>
/// </remarks>
internal static class XmpPacket
{
    /// <summary>
    /// The opening text PdfSharp writes ahead of the title, and the text that closes it.
    /// </summary>
    /// <remarks>
    /// Read off the emitted bytes rather than from the XMP specification: the alternative container
    /// and its language tag are PdfSharp's spelling, and a second spelling here would locate
    /// nothing.
    /// </remarks>
    internal const string TitleOpen = """<dc:title><rdf:Alt><rdf:li xml:lang="x-default">""";

    /// <summary>What closes the title — see <see cref="TitleOpen"/>.</summary>
    internal const string TitleClose = "</rdf:li></rdf:Alt></dc:title>";

    /// <summary>The opening text PdfSharp writes ahead of <c>/Creator</c>.</summary>
    internal const string CreatorToolOpen = "<xmp:CreatorTool>";

    /// <summary>What closes it.</summary>
    internal const string CreatorToolClose = "</xmp:CreatorTool>";

    /// <summary>
    /// The packet with every echoed DocInfo string spelled as XML text, or <see langword="null"/>
    /// when none of them needed correcting.
    /// </summary>
    /// <param name="packet">The metadata object's stream data, as PdfSharp wrote it.</param>
    /// <param name="meta">The metadata whose strings the packet echoes.</param>
    /// <param name="escaped">How many of the echoes arrived raw and were escaped.</param>
    /// <returns>
    /// The corrected packet, which is longer than <paramref name="packet"/> by four bytes per
    /// <c>&amp;</c> and three per <c>&lt;</c> or <c>&gt;</c>; or <see langword="null"/> when the
    /// packet was already correct, so a caller can skip a rewrite that would move no byte.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="meta"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An element this front expects is absent, or holds neither the string handed to DocInfo nor its
    /// escaped form. Either means the packet is not the one PdfSharp 6.2 writes, so nothing here can
    /// say whether it is well-formed and correcting it would be a guess.
    /// </exception>
    internal static byte[]? Escaped(ReadOnlySpan<byte> packet, PdfDocMeta meta, out int escaped)
    {
        ArgumentNullException.ThrowIfNull(meta);

        escaped = 0;

        // `copied` is how much of the packet the output already holds and `scan` is where the next
        // anchor is searched from. They are two variables because they move for different reasons:
        // an echo that needed no escaping advances the search without copying anything, and an
        // output built by advancing `copied` past it would have dropped those bytes.
        using var corrected = new MemoryStream(packet.Length + 32);
        int copied = 0;
        int scan = 0;

        foreach ((string Field, string Open, string Close, string Value) echo in Echoes(meta))
        {
            byte[] anchor = Encoding.UTF8.GetBytes(echo.Open);
            int found = packet[scan..].IndexOf(anchor);
            if (found < 0)
            {
                throw Malformed(
                    $"the packet carries no '{echo.Open}' after offset {scan} — PdfSharp 6.2 echoes "
                    + $"DocInfo's {echo.Field} into that element, in that order, and a packet that "
                    + "does not is one whose well-formedness this front cannot establish");
            }

            int at = scan + found + anchor.Length;
            byte[] raw = Encoding.UTF8.GetBytes(echo.Value);
            byte[] replacement = Encoding.UTF8.GetBytes(EscapeText(echo.Value));
            byte[] closer = Encoding.UTF8.GetBytes(echo.Close);

            if (Holds(packet, at, raw, closer))
            {
                scan = at + raw.Length;

                if (!raw.AsSpan().SequenceEqual(replacement))
                {
                    corrected.Write(packet[copied..at]);
                    corrected.Write(replacement);
                    copied = scan;
                    escaped++;
                }
            }
            else if (Holds(packet, at, replacement, closer))
            {
                // Already correct. A PdfSharp that started escaping lands here, and so does every
                // value that needed nothing — the two are the same case and neither is a rewrite.
                scan = at + replacement.Length;
            }
            else
            {
                throw Malformed(
                    $"the value after '{echo.Open}' is neither DocInfo's {echo.Field} nor its escaped "
                    + "form followed by the element's closing text. This front escapes the string it "
                    + "handed over and verifies it before writing, because the value can spell its "
                    + "own closing tag and a reader that searched for one would measure the wrong "
                    + "region");
            }
        }

        if (escaped == 0)
        {
            return null;
        }

        corrected.Write(packet[copied..]);
        return corrected.ToArray();
    }

    /// <summary>One string as XML text content: <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> as their
    /// predefined entities, everything else verbatim.</summary>
    /// <param name="value">The string.</param>
    /// <returns>The escaped string, or <paramref name="value"/> itself when it carries none of the three.</returns>
    internal static string EscapeText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.AsSpan().IndexOfAny('&', '<', '>') < 0)
        {
            return value;
        }

        var text = new StringBuilder(value.Length + 8);
        foreach (char character in value)
        {
            switch (character)
            {
                case '&':
                    text.Append("&amp;");
                    break;
                case '<':
                    text.Append("&lt;");
                    break;
                case '>':
                    text.Append("&gt;");
                    break;
                default:
                    text.Append(character);
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The index of the first character of <paramref name="value"/> that XML text content cannot
    /// carry, or <c>-1</c> when every one of them can.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <returns>The index, or <c>-1</c>.</returns>
    /// <remarks>
    /// <para>
    /// XML 1.0 §2.2 admits <c>#x9</c>, <c>#xA</c>, <c>#xD</c> and <c>#x20</c>–<c>#xD7FF</c>,
    /// <c>#xE000</c>–<c>#xFFFD</c>, <c>#x10000</c>–<c>#x10FFFF</c> as characters at all — so every
    /// other C0 control, the two non-characters at the end of the BMP and an unpaired surrogate
    /// cannot appear in a packet raw <em>or</em> as a character reference, and escaping is not what
    /// they need.
    /// </para>
    /// <para>
    /// <b><c>#xD</c> is excluded here although §2.2 admits it</b>, because §2.11 makes a parser
    /// normalise a literal <c>#xD</c> and a <c>#xD#xA</c> pair to a single <c>#xA</c> before the
    /// application sees it: a carriage return survives the file and not the read, so the packet's
    /// title would decode to something DocInfo's <c>/Title</c> does not equal, which is the one field
    /// FS-07 §7 row 2 names first. A tab and a line feed survive both and are admitted.
    /// </para>
    /// <para>
    /// <b>That exclusion is a choice, and unlike the paragraph above it is not an impossibility.</b>
    /// §2.11 normalises a <em>literal</em> carriage return; <c>&amp;#xD;</c> is expanded after that
    /// normalisation and decodes back to <c>#xD</c>, so a well-formed packet for such a title does
    /// exist and <see cref="EscapeText"/> simply does not write one — it emits the three predefined
    /// entities and no numeric character reference. Whether an XMP consumer and veraPDF accept a
    /// character reference inside <c>dc:title</c> is unmeasured until <c>F-PDF-a2b</c> lands, which
    /// is why the choice is recorded rather than taken here: FS-07 §7 states it as a choice and
    /// OPEN-16 carries it as a third candidate answer.
    /// </para>
    /// </remarks>
    internal static int FirstCharacterXmlTextCannotHold(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        // U+FFFE and U+FFFF, written as code points because they have no printable form and a
        // literal of either in a source file is a character an editor is free to mangle.
        const char firstNonCharacter = (char)0xFFFE;

        int index = 0;
        while (index < value.Length)
        {
            char character = value[index];

            if (character is '\t' or '\n')
            {
                index++;
                continue;
            }

            if (character < ' ' || character >= firstNonCharacter || char.IsLowSurrogate(character))
            {
                return index;
            }

            if (char.IsHighSurrogate(character))
            {
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1]))
                {
                    return index;
                }

                index += 2;
                continue;
            }

            index++;
        }

        return -1;
    }

    /// <summary>
    /// The DocInfo strings PdfSharp echoes into the packet, in the order it writes them, each with
    /// the element text around it and the value this front handed over.
    /// </summary>
    /// <param name="meta">The metadata.</param>
    /// <returns>The table.</returns>
    /// <remarks>
    /// <para>
    /// <b>Order is load-bearing</b>, not presentation: <see cref="Escaped"/> walks the packet once
    /// with a cursor, and that is what stops a value which spells a later element's opening text
    /// from being mistaken for that element.
    /// </para>
    /// <para>
    /// <b>Three of the five are empty, and that is asserted rather than assumed.</b> FS-07 §9 says
    /// Subject, Keywords and Author are never emitted, so this emitter sets none of them — and
    /// PdfSharp writes the element anyway, with nothing in it (measured on the saved bytes). Listing
    /// them with an empty expected value therefore costs no rewrite and buys the check: the day one
    /// of them is set, its value goes through the same escape as the title, and the day PdfSharp
    /// fills one from somewhere else the walk refuses rather than passing a packet nothing verified.
    /// </para>
    /// </remarks>
    private static (string Field, string Open, string Close, string Value)[] Echoes(PdfDocMeta meta) =>
    [
        ("/Keywords", "<pdf:Keywords>", "</pdf:Keywords>", string.Empty),
        ("/Title", TitleOpen, TitleClose, meta.Title ?? string.Empty),
        ("/Author", "<dc:creator><rdf:Seq><rdf:li>", "</rdf:li></rdf:Seq></dc:creator>", string.Empty),
        (
            "/Subject",
            """<dc:description><rdf:Alt><rdf:li xml:lang="x-default">""",
            "</rdf:li></rdf:Alt></dc:description>",
            string.Empty),
        ("/Creator", CreatorToolOpen, CreatorToolClose, meta.Creator),
    ];

    /// <summary>Whether one value sits at one offset and is followed by one closing text.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="at">Where the value would start.</param>
    /// <param name="value">The value's bytes.</param>
    /// <param name="closer">The element's closing text.</param>
    /// <returns>True when both are there.</returns>
    private static bool Holds(ReadOnlySpan<byte> packet, int at, ReadOnlySpan<byte> value, ReadOnlySpan<byte> closer)
    {
        if (at + value.Length + closer.Length > packet.Length)
        {
            return false;
        }

        return packet.Slice(at, value.Length).SequenceEqual(value)
            && packet.Slice(at + value.Length, closer.Length).SequenceEqual(closer);
    }

    /// <summary>The one exception this type throws, so every message reads the same way.</summary>
    /// <param name="what">What was wrong, as a clause.</param>
    /// <returns>The exception.</returns>
    private static InvalidOperationException Malformed(string what) => new(
        "The XMP packet PdfSharp wrote is not the one this front knows how to correct: " + what
        + ". FS-07 §7 rows 1 and 2 make the packet a required artefact that has to agree with "
        + "DocInfo, and PdfSharp echoes DocInfo's strings into it without XML-escaping them — so a "
        + "packet whose echoes cannot be found and verified is one whose well-formedness cannot be "
        + "established, and emitting it anyway would ship a document an XMP consumer cannot parse.");
}
