using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="XmpPacket"/> — the correction that makes the packet PdfSharp writes well-formed XML
/// (FS-07 §7 rows 1 and 2; ISO 19005-2 §6.6.2).
/// </summary>
/// <remarks>
/// <para>
/// The happy path is covered from the other end, over real emissions and through a real XML parser,
/// by <see cref="Fs07DeterminismTests"/>. What is here is the two things that cannot be reached from
/// a real emission: the escape and the character rule as functions, and the refusals — the packets
/// PdfSharp 6.2 does not write, where the honest answer is to stop rather than to correct bytes
/// nothing verified.
/// </para>
/// <para>
/// The packets below are hand-written miniatures in PdfSharp's own element shapes, cut down to the
/// five echoes and nothing else. They are not valid XMP in any other sense and are not meant to be.
/// </para>
/// </remarks>
public class XmpPacketTests
{
    /// <summary>The Producer echo, which the walk steps over rather than escaping.</summary>
    private const string Producer = "<pdf:Producer>PDFsharp 6.2.0 (Original: Rendlio Sheets 0.0.0)</pdf:Producer>";

    [Theory]
    [InlineData("Quarterly report", "Quarterly report")]
    [InlineData("Profit & Loss", "Profit &amp; Loss")]
    [InlineData("Q3 <draft>", "Q3 &lt;draft&gt;")]
    [InlineData("&<>", "&amp;&lt;&gt;")]
    [InlineData("", "")]
    [InlineData("already &amp; escaped", "already &amp;amp; escaped")]
    [InlineData("\"quoted\" and 'apostrophed'", "\"quoted\" and 'apostrophed'")]
    [InlineData("Umsätze in € — Q3", "Umsätze in € — Q3")]
    public void The_escape_is_the_three_predefined_entities_and_nothing_else(string value, string expected)
    {
        // XML 1.0 §2.4 requires `&` and `<` escaped in text content; `>` has to be escaped only in
        // a `]]>` sequence, and it is escaped unconditionally because a rule with an exception is a
        // rule that gets the exception wrong. A quote and an apostrophe need nothing outside an
        // attribute value, and PdfSharp's echoes are element content — so they pass through, which
        // keeps the correction to the three characters the measurement found.
        //
        // The `already &amp; escaped` row is the one worth reading twice: escaping is not
        // idempotent, and this function is not asked to guess whether a value was already escaped.
        // Escaped decides that, by matching against the string handed to DocInfo.
        Assert.Equal(expected, XmpPacket.EscapeText(value));
    }

    [Fact]
    public void A_value_with_no_metacharacter_comes_back_as_the_same_instance()
    {
        // Not a micro-optimisation: Escaped decides "nothing to do" by comparing the escaped form
        // with the raw one, and a copy that merely compares equal would still be the same decision.
        // What this row pins is that the common case allocates nothing, which is why the escape can
        // sit on every emission unconditionally.
        const string Value = "Quarterly report";

        Assert.Same(Value, XmpPacket.EscapeText(Value));
    }

    [Theory]
    [InlineData("Quarterly report", -1)]
    [InlineData("tab\there", -1)]
    [InlineData("line\nfeed", -1)]
    [InlineData("Umsätze in € — Q3", -1)]
    [InlineData("&<>\"'", -1)]
    public void A_value_XML_text_can_hold_is_accepted(string value, int expected)
    {
        // XML 1.0 §2.2 admits #x9 and #xA, so a tab and a line feed are ordinary text — and so is
        // everything from #x20 up bar the surrogates and the two non-characters. The metacharacter
        // row is here because these two rules are separate: `&` is a character XML can hold, and
        // holding it is what the escape is for.
        Assert.Equal(expected, XmpPacket.FirstCharacterXmlTextCannotHold(value));
    }

    [Fact]
    public void The_characters_XML_text_cannot_hold_are_reported_at_their_own_index()
    {
        // Written as code points rather than as escapes in a literal: none of them has a printable
        // form, and a literal of one in a source file is a byte an editor or a format gate is free
        // to mangle.
        const char CarriageReturn = (char)0x0D;
        const char Nul = (char)0x00;
        const char Bell = (char)0x07;
        const char Escape = (char)0x1F;
        const char HighSurrogate = (char)0xD800;
        const char LowSurrogate = (char)0xDC00;
        const char Replacement = (char)0xFFFD;
        const char FirstNonCharacter = (char)0xFFFE;
        const char LastNonCharacter = (char)0xFFFF;

        // #xD is a Char under §2.2 and is still excluded, because §2.11 normalises a literal one to
        // #xA before the application sees it — so it survives the file and not the read, and the
        // packet's title would decode to something DocInfo's /Title does not equal.
        Assert.Equal(0, XmpPacket.FirstCharacterXmlTextCannotHold(CarriageReturn.ToString()));
        Assert.Equal(2, XmpPacket.FirstCharacterXmlTextCannotHold("Q3" + CarriageReturn + " report"));

        // Every C0 control but tab and line feed.
        Assert.Equal(0, XmpPacket.FirstCharacterXmlTextCannotHold(Nul.ToString()));
        Assert.Equal(3, XmpPacket.FirstCharacterXmlTextCannotHold("rin" + Bell));
        Assert.Equal(1, XmpPacket.FirstCharacterXmlTextCannotHold("x" + Escape + "y"));

        // A surrogate is half a character: §2.2 excludes #xD800-#xDFFF from Char outright, and
        // UTF-8 cannot encode one — an encoder would substitute U+FFFD silently.
        Assert.Equal(4, XmpPacket.FirstCharacterXmlTextCannotHold("half" + HighSurrogate));
        Assert.Equal(0, XmpPacket.FirstCharacterXmlTextCannotHold(LowSurrogate + "half"));
        Assert.Equal(-1, XmpPacket.FirstCharacterXmlTextCannotHold("paired " + HighSurrogate + LowSurrogate + " is a character"));

        // U+FFFD is an ordinary character and U+FFFE/U+FFFF are not, which is the boundary a `>=`
        // could have put one code point out.
        Assert.Equal(-1, XmpPacket.FirstCharacterXmlTextCannotHold(Replacement.ToString()));
        Assert.Equal(0, XmpPacket.FirstCharacterXmlTextCannotHold(FirstNonCharacter.ToString()));
        Assert.Equal(0, XmpPacket.FirstCharacterXmlTextCannotHold(LastNonCharacter.ToString()));
    }

    [Fact]
    public void A_carriage_return_is_refused_by_choice_and_a_bell_by_impossibility()
    {
        // The rule above puts both characters in one refused set, and FS-07 §7, §9 and OPEN-17 turn
        // on their not being one case. The distinction is measurable, so it is measured here rather
        // than transcribed into prose that nothing checks — with the parser FS-07 §7 row 2 names.
        const char CarriageReturn = (char)0x0D;
        const char Bell = (char)0x07;

        // §2.11 normalises a *literal* #xD (and a #xD#xA pair) to a single #xA "on input, before
        // parsing"; a character reference is expanded after that, which is why Canonical XML writes
        // a carriage return in text content as `&#xD;` rather than losing it. So a well-formed
        // packet whose dc:title equals a /Title carrying one does exist.
        Assert.Equal(
            "Q3" + CarriageReturn + "report",
            XDocument.Parse("<a>Q3&#xD;report</a>").Root!.Value);
        Assert.Equal("Q3\nreport", XDocument.Parse("<a>Q3" + CarriageReturn + "report</a>").Root!.Value);

        // A bell is not a Char under §2.2 at all, so the reference is refused by the parser too —
        // there is no spelling for it, which is the half of the refused set that really is an
        // impossibility.
        Assert.Throws<XmlException>(() => XDocument.Parse("<a>alarm &#x7;</a>"));
        Assert.Throws<XmlException>(() => XDocument.Parse("<a>alarm " + Bell + "</a>"));

        // And the choice this front makes: the escape emits the three predefined entities and no
        // numeric character reference, so a carriage return arrives at the guard unspelt and is
        // refused with everything else. Changing that is OPEN-17's third candidate, not this test's.
        Assert.Equal(CarriageReturn.ToString(), XmpPacket.EscapeText(CarriageReturn.ToString()));
        Assert.Equal(0, XmpPacket.FirstCharacterXmlTextCannotHold(CarriageReturn.ToString()));
    }

    [Fact]
    public void A_packet_whose_echoes_need_nothing_is_left_alone()
    {
        // The `null` return is the signal a caller acts on: PdfSharpEmitter skips the splice
        // entirely, so a document whose strings carry none of the three characters comes out as the
        // bytes PdfSharp saved and every committed digest is unaffected by this correction existing.
        byte[] packet = Packet("Quarterly report", "Rendlio Sheets");

        byte[]? corrected = XmpPacket.Escaped(packet, Meta("Quarterly report", "Rendlio Sheets"), out int escaped);

        Assert.Null(corrected);
        Assert.Equal(0, escaped);
    }

    [Fact]
    public void Both_echoes_are_escaped_and_the_rest_of_the_packet_is_copied_verbatim()
    {
        // The ordered walk over more than one echo, which is what stops a value from being mistaken
        // for a later element: the title here spells xmp:CreatorTool's own opening text, and the
        // cursor is past the title before that anchor is searched for.
        const string Title = "see <xmp:CreatorTool> & the rest";
        const string Creator = "Acme & Co";
        byte[] packet = Packet(Title, Creator);

        byte[]? corrected = XmpPacket.Escaped(packet, Meta(Title, Creator), out int escaped);

        Assert.Equal(2, escaped);
        string text = Encoding.UTF8.GetString(Assert.IsType<byte[]>(corrected));

        Assert.Contains(
            XmpPacket.TitleOpen + "see &lt;xmp:CreatorTool&gt; &amp; the rest" + XmpPacket.TitleClose,
            text,
            StringComparison.Ordinal);
        Assert.Contains(
            XmpPacket.CreatorToolOpen + "Acme &amp; Co" + XmpPacket.CreatorToolClose,
            text,
            StringComparison.Ordinal);

        // Producer is stepped over rather than escaped — PdfSharp composes it around ours, so it is
        // not a string this front wrote. BeginDoc refuses a Producer that would need escaping.
        Assert.Contains(Producer, text, StringComparison.Ordinal);

        // The length is a derivation rather than a constant, so a row that edits the strings above
        // edits the number with them: the title carries one `<`, one `>` and one `&`, the creator
        // one `&`, and nothing else in the packet moves.
        int perAngle = "&lt;".Length - "<".Length;
        int perAmpersand = "&amp;".Length - "&".Length;

        Assert.Equal(packet.Length + (2 * perAngle) + (2 * perAmpersand), corrected!.Length);
    }

    [Fact]
    public void An_already_escaped_packet_is_accepted_and_reported_as_needing_nothing()
    {
        // The day PdfSharp starts escaping, the raw value is no longer at the anchor and the escaped
        // one is — so that packet is already correct and passes through untouched. Reported as zero
        // rather than as an error, and distinguishable from "carried no metacharacters" by the fact
        // that the title does.
        const string Title = "Profit & Loss";
        byte[] packet = Packet("Profit &amp; Loss", "Rendlio Sheets");

        byte[]? corrected = XmpPacket.Escaped(packet, Meta(Title, "Rendlio Sheets"), out int escaped);

        Assert.Null(corrected);
        Assert.Equal(0, escaped);
    }

    [Theory]
    [InlineData("<pdf:Keywords></pdf:Keywords>", "/Keywords")]
    [InlineData("<dc:creator><rdf:Seq><rdf:li></rdf:li></rdf:Seq></dc:creator>", "/Author")]
    [InlineData("<xmp:CreatorTool>Rendlio Sheets</xmp:CreatorTool>", "/Creator")]
    public void A_packet_missing_one_echo_is_refused_and_names_the_DocInfo_string(string element, string field)
    {
        // Every element is present in every packet PdfSharp 6.2 writes, even when the DocInfo entry
        // it echoes was never set — measured on the saved bytes, where an unset entry gives an EMPTY
        // element rather than no element. A packet missing one is a packet a different PdfSharp
        // wrote: nothing here can then say whether it is well-formed, and correcting it would be a
        // guess about a shape nobody has read.
        byte[] packet = Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(Packet("Profit & Loss", "Rendlio Sheets"))
                .Replace(element, string.Empty, StringComparison.Ordinal));

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => XmpPacket.Escaped(packet, Meta("Profit & Loss", "Rendlio Sheets"), out _));

        Assert.Contains("carries no", thrown.Message, StringComparison.Ordinal);
        Assert.Contains(field, thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_never_emitted_echo_that_is_not_empty_is_refused()
    {
        // FS-07 §9 says Subject, Keywords and Author are never emitted, so this emitter sets none of
        // them and the three elements are empty in every document it writes. Listing them with an
        // empty expected value costs no rewrite and buys this check: a value arriving in one of them
        // came from somewhere this front did not write, so the packet's well-formedness is not
        // something the escape can establish.
        byte[] packet = Encoding.UTF8.GetBytes(
            Encoding.UTF8.GetString(Packet("Quarterly report", "Rendlio Sheets"))
                .Replace(
                    "<pdf:Keywords></pdf:Keywords>",
                    "<pdf:Keywords>finance & tax</pdf:Keywords>",
                    StringComparison.Ordinal));

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => XmpPacket.Escaped(packet, Meta("Quarterly report", "Rendlio Sheets"), out _));

        Assert.Contains("neither DocInfo's /Keywords nor its escaped form", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_echo_holding_a_value_this_front_did_not_hand_over_is_refused()
    {
        // The verification that makes the escape exact rather than a search: the bytes after the
        // anchor have to BE the string handed to DocInfo, closed by the element's own text. A
        // PdfSharp that truncated the title, or normalised it, or wrote a different one, is refused
        // — because escaping a region nothing identified would rewrite whatever happened to be
        // there.
        byte[] packet = Packet("Profit & Loss", "Rendlio Sheets");

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => XmpPacket.Escaped(packet, Meta("Profit & Losses", "Rendlio Sheets"), out _));

        Assert.Contains("neither DocInfo's /Title nor its escaped form", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_title_that_spells_its_own_closing_text_is_escaped_from_the_opening_anchor()
    {
        // Measured on the saved bytes: a title of `</rdf:li></rdf:Alt></dc:title>` comes out as the
        // element's opening text followed by exactly those characters. A reader that had found the
        // value by searching forward for the closing text would have measured it EMPTY and escaped
        // nothing, leaving the packet ill-formed and reporting success. The anchor is the opening
        // text and the value is verified against the string handed over, so this row is the one that
        // says a search would have been wrong.
        const string Title = "</rdf:li></rdf:Alt></dc:title>";
        byte[] packet = Packet(Title, "Rendlio Sheets");

        byte[]? corrected = XmpPacket.Escaped(packet, Meta(Title, "Rendlio Sheets"), out int escaped);

        Assert.Equal(1, escaped);
        Assert.Contains(
            XmpPacket.TitleOpen
            + "&lt;/rdf:li&gt;&lt;/rdf:Alt&gt;&lt;/dc:title&gt;"
            + XmpPacket.TitleClose,
            Encoding.UTF8.GetString(Assert.IsType<byte[]>(corrected)),
            StringComparison.Ordinal);
    }

    /// <summary>A miniature packet in PdfSharp's element shapes, with the two echoes this front escapes.</summary>
    /// <param name="title">What <c>dc:title</c> holds, as written.</param>
    /// <param name="creator">What <c>xmp:CreatorTool</c> holds, as written.</param>
    /// <returns>The packet's UTF-8 bytes.</returns>
    private static byte[] Packet(string title, string creator) => Encoding.UTF8.GetBytes(
        "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n"
        + Producer + "<pdf:Keywords></pdf:Keywords>\n"
        + XmpPacket.TitleOpen + title + XmpPacket.TitleClose + "\n"
        + "<dc:creator><rdf:Seq><rdf:li></rdf:li></rdf:Seq></dc:creator>\n"
        + "<dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li></rdf:Alt></dc:description>\n"
        + XmpPacket.CreatorToolOpen + creator + XmpPacket.CreatorToolClose + "\n"
        + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
        + "<?xpacket end=\"w\"?>");

    /// <summary>The metadata the packet above echoes.</summary>
    /// <param name="title">FS-07 §9's Title.</param>
    /// <param name="creator">Its Creator.</param>
    /// <returns>The record.</returns>
    private static PdfDocMeta Meta(string? title, string creator) => new(
        title,
        "Rendlio Sheets 0.0.0",
        creator,
        PdfDates.DeterministicInstant,
        PdfDates.DeterministicInstant,
        new byte[PdfDocMeta.DocumentIdLength]);
}
