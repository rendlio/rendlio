using System.Globalization;
using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §7 rows 1 and 2, and FS-07 §9's half of them: the XMP packet a produced document carries,
/// written from the one <see cref="PdfDocMeta"/> DocInfo is written from.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this type exists at all — the packet in the file was never ours.</b> ADR-001 Addendum A
/// arm 4 measured that PdfSharp generates its own XMP packet at save time and repoints the catalog
/// at it, <c>SetPdfA()</c> included, so a second packet added through the public API lands in the
/// file orphaned. §A.5 then names exactly what that packet gets wrong and assigns it here: it
/// carries <b>no <c>pdfaid</c></b>, which is §7 row 1 unmet outright, and it carries an empty
/// <c>pdf:Keywords</c>, an empty <c>dc:creator</c> and an empty <c>dc:description</c> — the three
/// fields FS-07 §9 says are <em>never emitted</em>, present as empty strings, and an empty string
/// is not absence. Both are defects in the packet's <em>content</em>, which is the one thing §A.5
/// leaves open, so <see cref="PdfSharpEmitter.EndDoc"/> replaces the whole object with
/// <see cref="Packet"/>'s bytes after the save.
/// </para>
/// <para>
/// <b>Assembled as a string, deliberately.</b> FS-12 §13's RENDLIO005 makes every
/// <c>XmlReader</c>/<c>XDocument</c> creation go through <c>GuardedXml</c>, which is a
/// <em>reader's</em> hardening — entity expansion, DTDs, entity-bomb budgets — and has nothing to
/// harden on a writer whose whole vocabulary is the fixed element list below. Building the packet
/// from a <see cref="StringBuilder"/> reaches no XML API, so the rule is satisfied by not needing
/// an exemption rather than by taking one; a suppression here would be a definition-of-done
/// violation on its own. What a writer does owe is escaping, and <see cref="AppendEscaped"/> is
/// where that is done, once.
/// </para>
/// <para>
/// <b>Every value comes from <see cref="PdfDocMeta"/>, which is FS-07 §7 row 2's acceptance
/// verbatim</b> — "both generated from one <c>PdfDocMeta</c>". There is no second source and no
/// second spelling: <c>dc:title</c> is <see cref="PdfDocMeta.Title"/>, <c>pdf:Producer</c> is
/// <see cref="PdfDocMeta.Producer"/>, <c>xmp:CreatorTool</c> is <see cref="PdfDocMeta.Creator"/>,
/// the two dates are the record's two dates, and the two <c>xmpMM</c> ids are
/// <see cref="PdfDocumentId.Uuid"/> over its <see cref="PdfDocMeta.DocumentId"/>. Consistency is
/// therefore a property of the construction, not something a later test has to keep true.
/// </para>
/// <para>
/// <b>Three fields are absent because there is no code path that could write them.</b> FS-07 §9's
/// last row makes <c>Subject</c>, <c>Keywords</c> and <c>Author</c> never emitted; this type has no
/// parameter they could arrive on and <see cref="PdfDocMeta"/> has no member that holds them, so
/// their absence is structural. The same shape as §7 row 8's acceptance one layer up.
/// </para>
/// <para>
/// <b>Two date entries and not three.</b> <c>xmp:MetadataDate</c> is a standard XMP property and is
/// deliberately not written: FS-07 §8's item 1 states the packet carries <c>CreatorTool</c>,
/// <c>CreateDate</c> and <c>ModifyDate</c> and nothing else, and a third timestamp would be a
/// reading of the clock this front is forbidden (FS-00 §9) or a fourth spelling of one of the two
/// it is handed. <c>Fs07NonDeterministicModeTests</c> asserts the absence.
/// </para>
/// <para>
/// <b>Deterministic by construction.</b> No clock, no entropy, no culture-sensitive formatting —
/// every value that reaches the text goes through <see cref="CultureInfo.InvariantCulture"/>, and
/// the only inputs are the record's. FS-07 §8 needs the packet's bytes to be a function of
/// <see cref="PdfDocMeta"/> alone and they are.
/// </para>
/// </remarks>
internal static class PdfXmp
{
    /// <summary>
    /// The <c>pdfaid:part</c> FS-07 §7 row 1 names: PDF/A-<b>2</b>, i.e. ISO 19005-<b>2</b>.
    /// </summary>
    internal const string PdfAPart = "2";

    /// <summary>
    /// The <c>pdfaid:conformance</c> FS-07 §7 row 1 names: level <b>B</b>, ISO 19005-2's basic
    /// conformance level. Upper case, which is what ISO 19005-2 §6.6.4 admits and what veraPDF's
    /// <c>MainXMPPackage</c> rule reads.
    /// </summary>
    internal const string PdfAConformance = "B";

    /// <summary>
    /// The XMP packet id every XMP packet carries, fixed by the XMP specification (ISO 16684-1
    /// §7.3.2) rather than chosen here — it is a constant of the format, not an identifier of this
    /// document, which is what <c>xmpMM:DocumentID</c> is for.
    /// </summary>
    internal const string PacketId = "W5M0MpCehiHzreSzNTczkc9d";

    /// <summary>The XMP <c>pdfaid</c> schema namespace (ISO 19005-2 §6.6.4).</summary>
    internal const string PdfAIdNamespace = "http://www.aiim.org/pdfa/ns/id/";

    /// <summary>
    /// U+FEFF, the encoding signal ISO 16684-1 §7.3.2 puts inside the packet header's <c>begin</c>
    /// attribute. Written as a numeric cast rather than as an escape sequence so the byte does not
    /// sit in this source file looking like the byte-order mark the format gate forbids at the
    /// start of one.
    /// </summary>
    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>
    /// <c>#xD</c>, the one character XML 1.0 admits that this writer still declines — see
    /// <see cref="RefuseATitleXmlCannotHold"/> for why that is a choice rather than an
    /// impossibility. A code point rather than an escape, so a reader sees the value the clause
    /// names and no editor or format gate can mangle a bare control byte in this source.
    /// </summary>
    private const char CarriageReturn = (char)0x000D;

    /// <summary>
    /// The XMP date spelling, ISO 8601 in UTC with a literal <c>Z</c>.
    /// </summary>
    /// <remarks>
    /// The pair of <see cref="PdfDates.Format"/>, and pinned to it by
    /// <c>Fs07PdfA2bChecklistTests</c>: FS-07 §7 row 2 makes DocInfo and XMP agree on the dates, and two
    /// formatters over one <see cref="DateTimeOffset"/> is exactly where they could stop agreeing.
    /// Both convert to UTC first, so an offset-bearing instant lands as the same instant in both.
    /// </remarks>
    private const string DateFormat = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>
    /// The packet, as the bytes that become the metadata object's stream data.
    /// </summary>
    /// <param name="meta">The document's metadata — the single source FS-07 §7 row 2 requires.</param>
    /// <param name="profile">
    /// The conformance profile. <see cref="PdfProfile.PdfA2b"/> adds the <c>pdfaid</c> description
    /// and <see cref="PdfProfile.Pdf17"/> does not: FS-07 §7 row 1 has the packet "always written
    /// for PdfA2b", and a PDF 1.7 document that claimed <c>pdfaid:part 2</c> would be asserting a
    /// conformance nothing validated it against — a false statement in the file, which is worse
    /// than an absent one.
    /// </param>
    /// <returns>The packet's UTF-8 bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="meta"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not a declared <see cref="PdfProfile"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="PdfDocMeta.Title"/> carries a character XML 1.0 text content cannot hold — see
    /// <see cref="RefuseATitleXmlCannotHold"/>.
    /// </exception>
    internal static byte[] Packet(PdfDocMeta meta, PdfProfile profile)
    {
        ArgumentNullException.ThrowIfNull(meta);

        bool identify = profile switch
        {
            PdfProfile.PdfA2b => true,
            PdfProfile.Pdf17 => false,
            _ => throw new ArgumentOutOfRangeException(
                nameof(profile),
                profile,
                "FS-07 §7 row 1 states the pdfaid identification for PdfA2b and §7's checklist "
                    + "applies to no other profile. A further PdfProfile member needs its own "
                    + "reading of that row rather than inheriting one of these two."),
        };

        RefuseATitleXmlCannotHold(meta.Title);

        string uuid = "uuid:" + PdfDocumentId.Uuid(meta.DocumentId);
        var text = new StringBuilder();

        // ISO 16684-1 §7.3.2's header. The U+FEFF inside `begin` is the XMP specification's own
        // encoding signal and is a legal XML character in an attribute value.
        text.Append("<?xpacket begin=\"").Append(ByteOrderMark).Append("\" id=\"").Append(PacketId).Append("\"?>\n");
        text.Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n");
        text.Append("  <rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n");

        // FS-07 §9's Producer row. One rdf:Description per schema, which is the shape the XMP
        // specification's examples use and the shape PdfSharp's own packet had.
        text.Append("    <rdf:Description rdf:about=\"\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\">\n");
        text.Append("      <pdf:Producer>");
        AppendEscaped(text, meta.Producer);
        text.Append("</pdf:Producer>\n");
        text.Append("    </rdf:Description>\n");

        // FS-07 §9's Title row, third case: null omits the field, so the description that would
        // hold it is not written at all. An empty dc:title would be the "an empty string is not
        // absence" failure the same row names for Subject, Keywords and Author.
        if (meta.Title is not null)
        {
            text.Append("    <rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">\n");
            text.Append("      <dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">");
            AppendEscaped(text, meta.Title);
            text.Append("</rdf:li></rdf:Alt></dc:title>\n");
            text.Append("    </rdf:Description>\n");
        }

        text.Append("    <rdf:Description rdf:about=\"\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\">\n");
        text.Append("      <xmp:CreatorTool>");
        AppendEscaped(text, meta.Creator);
        text.Append("</xmp:CreatorTool>\n");
        text.Append("      <xmp:CreateDate>").Append(Instant(meta.CreationDate)).Append("</xmp:CreateDate>\n");
        text.Append("      <xmp:ModifyDate>").Append(Instant(meta.ModDate)).Append("</xmp:ModifyDate>\n");
        text.Append("    </rdf:Description>\n");

        // FS-07 §8.2's two ids, equal because a deterministic run has exactly one instance of a
        // document. Not escaped: a UUID is 32 hex digits and four hyphens by construction.
        text.Append("    <rdf:Description rdf:about=\"\" xmlns:xmpMM=\"http://ns.adobe.com/xap/1.0/mm/\">\n");
        text.Append("      <xmpMM:DocumentID>").Append(uuid).Append("</xmpMM:DocumentID>\n");
        text.Append("      <xmpMM:InstanceID>").Append(uuid).Append("</xmpMM:InstanceID>\n");
        text.Append("    </rdf:Description>\n");

        // FS-07 §7 row 1. ISO 19005-2 §6.6.4 makes this the PDF/A identification extension schema,
        // and it is a predefined PDF/A schema — so it needs no pdfaExtension description beside it,
        // which a private namespace would.
        if (identify)
        {
            text.Append("    <rdf:Description rdf:about=\"\" xmlns:pdfaid=\"").Append(PdfAIdNamespace).Append("\">\n");
            text.Append("      <pdfaid:part>" + PdfAPart + "</pdfaid:part>\n");
            text.Append("      <pdfaid:conformance>" + PdfAConformance + "</pdfaid:conformance>\n");
            text.Append("    </rdf:Description>\n");
        }

        text.Append("  </rdf:RDF>\n");
        text.Append("</x:xmpmeta>\n");

        // `end="r"` and not `end="w"`, and the difference is a statement about this file rather than
        // a formatting choice: ISO 16684-1 §7.3.2 makes `w` mean the packet may be rewritten in
        // place, which obliges the writer to leave padding for a longer replacement to fit. This
        // front leaves none — FS-07 §8 makes the whole file a function of its inputs, so a document
        // that needs different metadata is re-emitted rather than patched — and `r` is the honest
        // spelling of that. It also keeps the packet's length a function of the metadata alone,
        // which is what lets a fixture pin the produced bytes.
        text.Append("<?xpacket end=\"r\"?>");

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    /// <summary>
    /// One instant in the XMP date spelling.
    /// </summary>
    /// <param name="instant">The instant; converted to UTC first, as <see cref="PdfDates.Format"/> does.</param>
    /// <returns>The date text, e.g. <c>2000-01-01T00:00:00Z</c>.</returns>
    internal static string Instant(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString(DateFormat, CultureInfo.InvariantCulture) + "Z";

    /// <summary>
    /// Refuses a title that XML 1.0 text content cannot hold, before any object exists.
    /// </summary>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">
    /// The title carries a character outside XML 1.0's <c>Char</c> production.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>What is and is not refused.</b> <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> are ordinary
    /// title characters and are <em>escaped</em>, not refused — that is the whole of RE-943's
    /// finding against PdfSharp's packet, which wrote them raw and left the packet not well-formed
    /// XML. What no escape can carry is XML 1.0's own character repertoire: the C0 controls other
    /// than tab, line feed and carriage return, an unpaired surrogate, and the two non-characters
    /// at the top of the BMP. A numeric character reference does not help — XML 1.0 §4.1 forbids
    /// one that resolves to a character outside <c>Char</c> — so there is no spelling of such a
    /// title inside a conforming packet.
    /// </para>
    /// <para>
    /// <b>The two halves of the refused set are not one case.</b> Everything above is an
    /// <em>impossibility</em>: no spelling of such a character exists inside a conforming packet. A
    /// carriage return is refused by <em>choice</em>, and FS-07 §7, §9 and OPEN-17 all turn on the
    /// difference. XML 1.0 §2.2 admits <c>#xD</c>, and §2.11 normalises only a <em>literal</em> one
    /// away "on input, before parsing" — a numeric character reference is expanded after that, so
    /// <c>&amp;#xD;</c> decodes back to <c>#xD</c> and a well-formed packet whose <c>dc:title</c>
    /// equals a <c>/Title</c> carrying one does exist. <see cref="AppendEscaped"/> emits the three
    /// predefined entities and no numeric character reference, so this declines that title too.
    /// What is missing is the measurement, not the spelling — whether an XMP consumer and veraPDF
    /// accept a character reference inside <c>dc:title</c>. FS-07 OPEN-17 carries it as the third
    /// candidate; do not read the paragraph above as covering this case.
    /// </para>
    /// <para>
    /// <b>Refused rather than sanitised, and refused here rather than deeper.</b> FS-00 §10 makes a
    /// silent approximation a defect: a title with the control byte dropped is a document whose
    /// metadata is not what the caller asked for and which says nothing about the difference. The
    /// emitter reaches no <c>ReportBuilder</c> (FS-08 §2 rule 1, the same gap FS-07 OPEN-7
    /// records), so a refusal is the only diagnosable answer available at this seam.
    /// <see cref="PdfSharpEmitter.BeginDoc"/> calls it before any object is created, so a refused
    /// document leaves nothing half-built.
    /// </para>
    /// </remarks>
    internal static void RefuseATitleXmlCannotHold(string? title)
    {
        if (title is null)
        {
            return;
        }

        for (int index = 0; index < title.Length; index++)
        {
            char character = title[index];

            // #xD is refused by CHOICE, and it is the half of the set that is not an impossibility.
            // §2.2 admits a carriage return and §2.11 normalises only a *literal* one, so `&#xD;` —
            // expanded after that normalisation — decodes back to #xD: a well-formed packet whose
            // dc:title equals a /Title carrying one does exist. AppendEscaped emits the three
            // predefined entities and no numeric character reference, so a title carrying one would
            // otherwise reach the packet unspelt and decode to something DocInfo's /Title does not
            // equal — which is the one field FS-07 §7 row 2 names first. Emitting `&#xD;` instead is
            // FS-07 OPEN-17's third candidate and needs the measurement that row asks for; until
            // then this declines the title rather than writing a packet row 2 fails.
            if (character == CarriageReturn)
            {
                throw new InvalidOperationException(
                    "The document title carries a carriage return at index "
                    + index.ToString(CultureInfo.InvariantCulture)
                    + ". XML 1.0 §2.11 normalises a literal one away on the read, and the packet this "
                    + "front writes emits no &#xD; to write instead — so the packet's dc:title would "
                    + "not decode to DocInfo's /Title, which FS-07 §7 row 2 requires. FS-07 §9 makes "
                    + "the title IrMeta.Title verbatim or the input filename stem, so the value is "
                    + "the caller's to correct; this emitter refuses the document rather than "
                    + "changing it silently (FS-00 §10). FS-07 OPEN-17 carries the alternative.");
            }

            if (IsXmlCharacter(title, index))
            {
                // A well-formed pair is two chars; stepping the extra one keeps its low half from
                // being read as a lone surrogate on the next iteration.
                if (char.IsHighSurrogate(character))
                {
                    index++;
                }

                continue;
            }

            throw new InvalidOperationException(
                "The document title carries U+"
                + ((int)character).ToString("X4", CultureInfo.InvariantCulture)
                + " at index "
                + index.ToString(CultureInfo.InvariantCulture)
                + ", which XML 1.0's Char production does not admit — not as a literal and not as a "
                + "numeric character reference (XML 1.0 §4.1). FS-07 §7 rows 1 and 2 put the title "
                + "in the XMP packet as well as in DocInfo, so there is no spelling of this title "
                + "that leaves the packet well-formed. FS-07 §9 makes the title IrMeta.Title "
                + "verbatim or the input filename stem, so the value is the caller's to correct; "
                + "this emitter refuses the document rather than dropping the character silently "
                + "(FS-00 §10).");
        }
    }

    /// <summary>
    /// Whether the character at one index is inside XML 1.0's <c>Char</c> production.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index.</param>
    /// <returns>True when XML 1.0 admits it in text content.</returns>
    /// <remarks>
    /// XML 1.0 fifth edition, §2.2: <c>#x9 | #xA | #xD | [#x20-#xD7FF] | [#xE000-#xFFFD] |
    /// [#x10000-#x10FFFF]</c>. The last range is reached through a surrogate pair, so a lone
    /// surrogate — high or low — is outside the production and is what the pair check separates
    /// from a well-formed one. The bounds are numeric casts rather than escape sequences so a
    /// reader of this source sees the code points the clause names.
    /// </remarks>
    private static bool IsXmlCharacter(string text, int index)
    {
        char character = text[index];

        if (character is '\t' or '\n' or '\r')
        {
            return true;
        }

        if (char.IsSurrogate(character))
        {
            return char.IsSurrogatePair(text, index);
        }

        return character is >= ' ' and <= (char)0xD7FF
            || character is >= (char)0xE000 and <= (char)0xFFFD;
    }

    /// <summary>
    /// Appends text as XML character data, escaping the three characters that would otherwise be
    /// markup.
    /// </summary>
    /// <param name="text">The packet under construction.</param>
    /// <param name="value">The value to write.</param>
    /// <remarks>
    /// <c>&gt;</c> is escaped although XML 1.0 §2.4 requires it only in the <c>]]&gt;</c> sequence:
    /// escaping it unconditionally makes the rule "these three, always" rather than "these two, and
    /// the third when the two before it are right brackets", and the second rule is the one an edit
    /// gets wrong. The quotation marks need nothing — every value written through here is element
    /// content, never an attribute value.
    /// </remarks>
    private static void AppendEscaped(StringBuilder text, string value)
    {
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
    }
}
