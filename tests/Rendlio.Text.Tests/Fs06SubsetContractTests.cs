using System.Security.Cryptography;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §11's subsetting contract, pinned against the front that consumes it and against
/// arithmetic.
/// <para>
/// §11 is a cross-front binary-format seam: FS-06 produces the subset and the six-letter tag,
/// FS-07 §1's <c>IPdfEmitter.EmbedFont</c> takes both as parameters and derives neither. <b>Half
/// of that seam now has code behind it</b> — <c>FontSubsetter</c> ships §11, and
/// <see cref="The_implementation_computes_the_tag_this_file_reads_out_of_the_clause"/> and
/// <see cref="The_implementation_refuses_the_operand_widths_the_clause_forecloses"/> hold it
/// against the clause this file read independently. FS-07's emitter is still week-5 work, so its
/// half is prose alone and nothing in the build stops the two documents from drifting apart
/// before it is written. That is the situation <c>Fs02SeamContractTests</c> names in its own
/// summary: a seam that drifts before the code lands is not a documentation nit, it is a wrong
/// implementation. These tests are FS-06's counterpart, in the shape
/// <c>SandboxPolicyContractTests</c> already uses for FS-06 §1.
/// </para>
/// <para>
/// The arithmetic half matters because §11.5's tag is the front's determinism obligation — the
/// standing Friday scoreboard metric, and the acceptance anchor of
/// <c>spec/fixtures/TXT/subset-determinism</c>: identical across runs and across
/// linux-x64 ↔ win-x64. A formula whose operands read two ways cannot deliver that, and
/// <see cref="Each_rejected_reading_of_the_operands_yields_a_different_tag"/> shows the three
/// misreadings §11.5 forecloses are not hypothetical — each produces a different six-letter tag
/// from the same font and the same glyphs.
/// </para>
/// </summary>
public sealed class Fs06SubsetContractTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>
    /// The payload members of <c>EmbedFont</c>, each mapped to the words §11.6's handoff
    /// enumeration has to spell for it. <c>fontId</c> is deliberately absent: §11.6 is keyed
    /// "per font", which is that parameter.
    /// <para>
    /// The map is the one piece of translation these tests author, because one side is a C#
    /// signature and the other is a sentence. It is written out rather than inferred so that a
    /// reader can disagree with it in review.
    /// </para>
    /// </summary>
    private static readonly (string Parameter, string Words)[] HandoffMembers =
    [
        ("subsetBytes", "subset bytes"),
        ("subsetTag", "subset tag"),
        ("usedGids", "used-gid set"),
        ("gidToUnicode", "gid → unicode string"),
    ];

    /// <summary>
    /// A fixed font identity for the arithmetic below: the SHA-256 of the ASCII text
    /// <c>Carlito</c>, so a reader can regenerate it without this test. It stands in for
    /// <c>ResolvedFont.SourceSha256</c>, which §1 defines as the digest of the font file's bytes;
    /// nothing here depends on it being a real font's digest, only on it being 32 fixed bytes
    /// with a canonical lowercase-hex spelling.
    /// </summary>
    private const string SourceSha256Hex =
        "2a8491e3f62ca584b13f28c741263ee5c38af77d145d35631bcd1a18a9d9b886";

    /// <summary>
    /// A retained gid set in §11.5's terms: the used gids plus the always-retained gid 0 of
    /// rule 1, ascending. 1000 is present so that one entry needs both of its bytes — a
    /// single-byte or little-endian reading of the list changes the answer, which is what
    /// <see cref="Each_rejected_reading_of_the_operands_yields_a_different_tag"/> checks.
    /// </summary>
    private static readonly ushort[] RetainedGids = [0, 3, 36, 68, 1000];

    /// <summary>
    /// The tag §11.5 yields for <see cref="SourceSha256Hex"/> and <see cref="RetainedGids"/>.
    /// Computed by this file's own reading of the clause, and written down before any
    /// implementation existed to copy it from —
    /// <see cref="The_implementation_computes_the_tag_this_file_reads_out_of_the_clause"/> is the
    /// assertion that <c>FontSubsetter</c>, written from the same prose afterwards, agrees. If they
    /// ever disagree, §11.5 is the oracle.
    /// </summary>
    private const string PinnedTag = "PJVFKX";

    [Fact]
    public void The_handoff_record_carries_every_payload_argument_EmbedFont_requires()
    {
        // The defect this pins: §11.6 listed three members — subset bytes, used-gid set,
        // gid → unicode map — for a call that takes four payload arguments. An implementer
        // following §11.6 literally hands FS-07 a required parameter with no source, and the
        // §11.5 formula then has to be implemented on both sides of a seam neither front owns
        // end to end. FS-07 §2's ADR-001 swap criteria price that outcome: "inability to honour
        // the FS-06 §11 subset/tag contract byte-exactly" is what triggers building an in-house
        // emitter at M4.
        string handoff = HandoffEnumeration();

        foreach ((string parameter, string words) in HandoffMembers)
        {
            // Ordinal, ignoring case only so that the FS may open a sentence with the phrase —
            // the repo's comparison discipline, and the one SandboxPolicyContractTests uses to
            // pair a deny-list row against the FS module that spells it.
            handoff.Contains(words, StringComparison.OrdinalIgnoreCase).ShouldBeTrue(
                $"FS-06 §11.6's handoff enumeration does not account for EmbedFont's "
                + $"'{parameter}' parameter (expected the words '{words}'). FS-07 §1 takes it "
                + "and never derives it, so a handoff record short of it hands the consuming "
                + "front a required argument with nowhere to get it.");
        }
    }

    [Fact]
    public void The_declaration_quoted_by_FS06_is_the_one_FS07_publishes()
    {
        // §11.6 quotes EmbedFont's signature to say why the tag rides the handoff. A quoted
        // copy can drift from the declaration it quotes — a renamed or reordered parameter in
        // FS-07 §1 would leave FS-06 describing a call that no longer exists, and this is the
        // only place the two documents are held together.
        string published = ParameterList(Doc(Fs07), Fs07);
        string quoted = ParameterList(Doc(Fs06), Fs06);

        quoted.ShouldBe(
            published,
            customMessage:
                $"FS-06 §11.6 quotes EmbedFont as ({quoted}) but FS-07 §1 declares it as "
                + $"({published}). One of the two documents moved without the other.");
    }

    [Fact]
    public void Both_operands_of_the_tag_formula_are_pinned_in_the_text()
    {
        // §11.5's formula hashes two operands, and each of them had a second plausible reading:
        // whether `sourceSha256Bytes` is the raw digest or the UTF-8 of its hex spelling, and
        // whether `sortedGidListBigEndian` includes the always-retained gid 0 of rule 1. A
        // formula is not deterministic across two implementations just because SHA-256 is
        // deterministic — its inputs have to be spelled too.
        string subsetting = Section(Doc(Fs06), "## 11. Subsetting contract");

        subsetting.ShouldContain(
            "32 raw digest bytes",
            customMessage:
                "FS-06 §11.5 no longer pins the first operand of the tag hash. Without it, "
                + "`sourceSha256Bytes` reads either as the digest or as the UTF-8 of its hex "
                + "text, and the two produce different tags for the same font.");

        subsetting.ShouldContain(
            "the used gids plus the always-retained gid 0",
            customMessage:
                "FS-06 §11.5 no longer pins the second operand of the tag hash. Without it, "
                + "`sortedGidListBigEndian` does not say whether rule 1's always-retained gid 0 "
                + "is in the hashed list.");

        subsetting.ShouldContain(
            "two bytes big-endian",
            customMessage:
                "FS-06 §11.5 no longer pins the gid width and byte order, so the same retained "
                + "set hashes differently on two implementations.");

        // The determinism rule the whole clause exists to serve, and the one RENDLIO002 enforces
        // once there is code to enforce it against.
        subsetting.ShouldContain("Content-derived, never random");
    }

    [Fact]
    public void The_retained_table_rule_says_what_becomes_of_a_glyphs_hinting_program()
    {
        // §11.2 lists the tables a subset keeps, and for a while said nothing about the bytes
        // inside a record it keeps. That silence was a decision made only by the absence of code:
        // a glyph program CALLs FDEFs from `fpgm` and reads control values from `cvt `, neither of
        // which is in the retained list, so carrying one over leaves references the subset cannot
        // satisfy and a rendering that depends on how forgiving the viewer is. The clause now
        // states the answer, and this is what keeps it stated.
        string subsetting = Section(Doc(Fs06), "## 11. Subsetting contract");

        subsetting.ShouldContain(
            "drops its hinting program",
            customMessage:
                "FS-06 §11.2 no longer says what a retained glyf record does with its hinting "
                + "program. The subset keeps no fpgm, prep or cvt , so the two readings — carry it "
                + "or remove it — differ in whether the embedded font references tables that are "
                + "not in the file, and the answer cannot live only in src/Rendlio.Text.");

        foreach (string field in (string[])["instructionLength", "WE_HAVE_INSTRUCTIONS"])
        {
            subsetting.ShouldContain(
                field,
                customMessage:
                    $"FS-06 §11.2 no longer names {field}. The two record shapes carry a program "
                    + "in different fields, so a clause that named neither would leave one of them "
                    + "to be guessed at.");
        }
    }

    [Fact]
    public void The_pinned_reading_is_executable_and_yields_one_tag()
    {
        // The point of pinning prose is that it becomes computable. If this ever disagrees with
        // src/Rendlio.Text's implementation, §11.5 is the oracle and the tag is a G1 determinism
        // failure, not a test to relax.
        Tag(RawDigestBytes(), BigEndian(RetainedGids)).ShouldBe(PinnedTag);
    }

    [Fact]
    public void The_implementation_computes_the_tag_this_file_reads_out_of_the_clause()
    {
        // The sentence above this suite's own <see cref="PinnedTag"/> said what would happen once
        // `Rendlio.Text` shipped §11: its tag for these inputs is this string or one of them is
        // wrong. This is that assertion. It is deliberately two independent expressions of one
        // clause — this file's <see cref="Tag"/> was written from the prose before any
        // implementation existed, and `FontSubsetter.SubsetTag` was written from the prose after —
        // so agreement here is agreement about §11.5 and not a capture of either.
        FontSubsetter.SubsetTag(RawDigestBytes(), RetainedGids).ShouldBe(PinnedTag);
    }

    [Fact]
    public void The_implementation_refuses_the_operand_widths_the_clause_forecloses()
    {
        // §11.5's first operand is 32 bytes because it is a SHA-256 digest. The hex-text reading it
        // forecloses is 64 bytes long, so handing those bytes over is the mistake the clause names,
        // and it is refused rather than hashed into a plausible six letters.
        Should.Throw<ArgumentException>(() => FontSubsetter.SubsetTag(HexTextBytes(), RetainedGids))
            .Message.ShouldContain("32 raw digest bytes");
    }

    [Fact]
    public void Each_rejected_reading_of_the_operands_yields_a_different_tag()
    {
        // §11.5 justifies pinning with "a tag derived two ways is two tags". This is that
        // sentence as arithmetic: same font, same glyphs, three readings the clause forecloses,
        // three different tags. It is what makes the amendment load-bearing rather than tidy.
        string pinned = Tag(RawDigestBytes(), BigEndian(RetainedGids));

        // (a) hashing the lowercase-hex text instead of the digest it spells.
        string hexTextReading = Tag(HexTextBytes(), BigEndian(RetainedGids));

        // (b) omitting rule 1's always-retained gid 0 from the hashed list.
        string withoutGidZero = Tag(
            RawDigestBytes(),
            BigEndian([.. RetainedGids.Where(static gid => gid != 0)]));

        // (c) little-endian gids.
        string littleEndianReading = Tag(RawDigestBytes(), LittleEndian(RetainedGids));

        hexTextReading.ShouldNotBe(pinned);
        withoutGidZero.ShouldNotBe(pinned);
        littleEndianReading.ShouldNotBe(pinned);

        new[] { pinned, hexTextReading, withoutGidZero, littleEndianReading }
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(4, "each foreclosed reading should be distinguishable from the others too");
    }

    [Fact]
    public void The_tag_is_six_letters_drawn_from_the_uppercase_ascii_alphabet()
    {
        // The shape FS-07 embeds as `TAG+Family`; PDF subset prefixes are six uppercase letters.
        // Asserted over many inputs rather than the one pinned above, because `'A' + b mod 26`
        // is the kind of expression that is right for a sampled byte and wrong at a boundary.
        for (ushort gid = 0; gid < 512; gid++)
        {
            string tag = Tag(RawDigestBytes(), BigEndian([0, gid]));

            tag.Length.ShouldBe(6);
            tag.ShouldAllBe(character => character >= 'A' && character <= 'Z');
        }
    }

    /// <summary>
    /// §11.5's formula: six letters from the leading bytes of
    /// <c>SHA256(firstOperand ∥ secondOperand)</c>.
    /// </summary>
    /// <param name="firstOperand">The font identity operand.</param>
    /// <param name="secondOperand">The retained-gid-list operand.</param>
    /// <returns>The six-letter subset tag.</returns>
    private static string Tag(byte[] firstOperand, byte[] secondOperand)
    {
        byte[] hash = SHA256.HashData([.. firstOperand, .. secondOperand]);
        return string.Concat(
            Enumerable.Range(0, 6).Select(index => (char)('A' + (hash[index] % 26))));
    }

    /// <summary>The pinned first operand: the 32 raw digest bytes.</summary>
    /// <returns>The digest bytes.</returns>
    private static byte[] RawDigestBytes() => Convert.FromHexString(SourceSha256Hex);

    /// <summary>
    /// The foreclosed first operand: the digest's lowercase-hex spelling as text. Hex is ASCII,
    /// so its bytes are its UTF-8 encoding and no encoder is needed to say so.
    /// </summary>
    /// <returns>The hex text's bytes.</returns>
    private static byte[] HexTextBytes() => [.. SourceSha256Hex.Select(static character => (byte)character)];

    /// <summary>The pinned second operand: ascending gids, two bytes big-endian each.</summary>
    /// <param name="gids">The retained gid set.</param>
    /// <returns>The encoded list.</returns>
    private static byte[] BigEndian(ushort[] gids) =>
        [.. gids.Order().SelectMany(static gid => new[] { (byte)(gid >> 8), (byte)(gid & 0xFF) })];

    /// <summary>The foreclosed byte order, for the discrimination test only.</summary>
    /// <param name="gids">The retained gid set.</param>
    /// <returns>The encoded list.</returns>
    private static byte[] LittleEndian(ushort[] gids) =>
        [.. gids.Order().SelectMany(static gid => new[] { (byte)(gid & 0xFF), (byte)(gid >> 8) })];

    /// <summary>
    /// §11.6's handoff enumeration — the prose up to the <c>EmbedFont</c> quote. Cut there on
    /// purpose: the quoted signature names every parameter, so a test that read the whole clause
    /// would find "subset tag" in the quote and pass on a document that never says the tag is
    /// handed over.
    /// </summary>
    /// <returns>The enumeration text.</returns>
    private static string HandoffEnumeration()
    {
        string subsetting = Section(Doc(Fs06), "## 11. Subsetting contract");

        int start = subsetting.IndexOf("hands FS-07", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            "FS-06 §11.6's handoff sentence is gone — it is the only statement of what FS-06 "
                + "gives FS-07 per font.");

        int end = subsetting.IndexOf("EmbedFont", start, StringComparison.Ordinal);
        return end < 0 ? subsetting[start..] : subsetting[start..end];
    }

    /// <summary>
    /// The whitespace-normalised parameter list of the single <c>EmbedFont(</c> declaration in a
    /// document. FS-07 wraps it across two lines and FS-06 quotes it on one, so the text differs
    /// while the contract does not.
    /// </summary>
    /// <param name="markdown">The document text.</param>
    /// <param name="path">The document's repo-relative path, for the failure message.</param>
    /// <returns>The parameter list, without the surrounding parentheses.</returns>
    private static string ParameterList(string markdown, string path)
    {
        int open = markdown.IndexOf("EmbedFont(", StringComparison.Ordinal);
        open.ShouldBeGreaterThanOrEqualTo(0, $"{path} spells no EmbedFont(...) declaration");
        open += "EmbedFont(".Length;

        int close = markdown.IndexOf(')', open);
        close.ShouldBeGreaterThanOrEqualTo(open, $"{path} has an unterminated EmbedFont parameter list");

        return string.Join(' ', markdown[open..close].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Reads a repo document, the way the FS-contract suites already do.</summary>
    /// <param name="relative">Repo-relative path.</param>
    /// <returns>The file's text.</returns>
    private static string Doc(string relative) => TextRepoPaths.Doc(relative);

    /// <summary>
    /// One <c>## </c> section of a Markdown document, matched on a heading prefix.
    /// </summary>
    /// <param name="markdown">The document text.</param>
    /// <param name="heading">The heading prefix to cut from.</param>
    /// <returns>The section text.</returns>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }
}
