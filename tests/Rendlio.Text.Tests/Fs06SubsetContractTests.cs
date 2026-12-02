using System.Security.Cryptography;
using System.Text.RegularExpressions;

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
/// <para>
/// RE-765 added a second arithmetic half, for the same reason and in the same shape. §11.6 now
/// hands over the face's own advance per gid, and FS-07 §4 turns it into a <c>/W</c> entry and a
/// <c>TJ</c> adjustment — a chain of three rules across two documents with no code on either side
/// of it yet. <see cref="The_handed_over_advance_lands_FS07_4s_pen_on_the_shaped_advance"/> is that
/// chain computed out of the prose on the real face, and
/// <see cref="Deriving_the_adjustment_from_the_exact_quotient_leaves_the_pen_off"/> is the
/// reading §4 forecloses, shown to differ.
/// </para>
/// </summary>
public sealed partial class Fs06SubsetContractTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>
    /// The one sfnt reader outside this project FS-06 §11.6 admits: <c>glyf</c> contours, in the
    /// leaf both back-ends reference, so FS-07 §11's raster glyphs and FS-07 §7 row 5's PDF
    /// placeholder are one record read twice (RE-691).
    /// </summary>
    private const string SharedOutlineReader = "src/Rendlio.Ir/SfntGlyphOutlines.cs";

    /// <summary>
    /// Every file under <c>src/</c> that decodes a <c>glyf</c> record's contours, in the ordinal
    /// order <see cref="ReadersUnderSrc"/> returns. Two implementations, three files: the shared
    /// one, and §13's — <c>SfntGlyphSource</c> extracts the points and composites,
    /// <c>GlyphOutlineSource</c> walks them into FS-08 §3.1's commands.
    /// </summary>
    /// <remarks>
    /// <b>Named, not derived from a path.</b> §13's decoder is the residual FS-06 OPEN-19 records
    /// and RE-1017 folds, so it is admitted here as an exception rather than by a rule — which is
    /// exactly what the path allow-rule in the two older sweeps could not express, and why they
    /// stayed green when RE-1003 put a second contour decoder inside <c>src/Rendlio.Text/</c>.
    /// </remarks>
    private static readonly string[] ContourDecoders =
    [
        SharedOutlineReader,
        "src/Rendlio.Text/GlyphOutlineSource.cs",
        "src/Rendlio.Text/SfntGlyphSource.cs",
    ];

    /// <summary>
    /// The payload members of <c>EmbedFont</c>, each mapped to the words §11.6's handoff
    /// enumeration has to spell for it. <c>font</c> — the <c>IrFont</c> record — is deliberately
    /// absent: §11.6 is keyed "per font", which is that parameter.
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
        ("gidToAdvance", "gid → advance"),
        ("unitsPerEm", "unitsPerEm"),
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
        //
        // RE-765 made the same defect twice over: §4's `nominalAdvance` and its `/W` array both
        // want the font's own advance per gid, and the four-member handoff carried none. The map
        // and its `unitsPerEm` are now members five and six, and this loop is what keeps them
        // written down on the producing side.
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
    public void The_advance_member_states_its_unit_and_that_the_em_travels_with_it()
    {
        // RE-765's done-when, as an assertion. A `gid → advance` map whose unit is unstated is
        // worse than no member at all: design units and thousandths-of-an-em differ by a factor
        // this front and FS-07 would each supply once, and the resulting /W array would be wrong by
        // upem/1000 with nothing in either document to catch it. The em has to be named for the
        // same reason — it is the denominator, and it is not on the far side.
        string subsetting = Section(Doc(Fs06), "## 11. Subsetting contract");

        subsetting.ShouldContain(
            "in font design units",
            customMessage:
                "FS-06 §11.6 no longer states the unit of the advance it hands over. Design units "
                + "and PDF's thousandths-of-an-em are the two readings, and they differ by "
                + "unitsPerEm/1000.");

        // Against the enumeration rather than the section, because the section also holds the
        // quoted EmbedFont signature — where `unitsPerEm` is a parameter name and would satisfy a
        // whole-section search on a document whose prose had stopped saying the em travels.
        HandoffEnumeration().ShouldContain(
            "unitsPerEm",
            customMessage:
                "FS-06 §11.6 no longer names the em the advances are measured in. FS-07 cannot "
                + "read head.unitsPerEm without a second sfnt reader, which is the thing this "
                + "handoff exists to avoid.");

        subsetting.ShouldContain(
            "total over the retained gid set",
            customMessage:
                "FS-06 §11.6 no longer says the advance map is total. FS-07 §4 writes a /W entry "
                + "per drawn glyph from it, so a partial map would silently leave glyphs to PDF's "
                + "/DW default — which is 1000, not the face's advance.");
    }

    [Fact]
    public void FS07_4_takes_nominalAdvance_from_the_handoff_and_not_from_nowhere()
    {
        // The other side of the same seam. FS-07 §4's TJ rule needs the font's own advance per gid
        // and, until RE-765, said so while naming no source — the state OPEN-6 tracked. What must
        // stay written on that side is that the number arrives, and that /W is derived from it by
        // the 1/1000-em scaling rather than by a second reading of the subset bytes.
        string mapping = Section(Doc(Fs07), "## 4. Op → PDF operator mapping");

        mapping.ShouldContain(
            "advance × 1000 / unitsPerEm",
            customMessage:
                "FS-07 §4 no longer states how a design-unit advance becomes a /W entry. Without "
                + "it the handoff's unit and PDF's differ by a factor neither document supplies.");

        mapping.ShouldContain(
            "gidToAdvance",
            customMessage:
                "FS-07 §4 no longer names the handoff member `nominalAdvance` comes from, which is "
                + "the gap OPEN-6 tracked and RE-765 closed.");

        // The load-bearing half, and the one a reader is likeliest to drop as pedantry: §4 fixes
        // the derivation but not the spelling, so the only thing standing between a rounded /W and
        // a pen that drifts along the run is this sentence.
        mapping.ShouldContain(
            "the number written into `/W`",
            customMessage:
                "FS-07 §4 no longer says `nominalAdvance` is taken from the value written into /W "
                + "rather than from the exact quotient. §4 fixes no spelling for that value, so "
                + "without this sentence the two readings are both open and they disagree.");
    }

    [Fact]
    public void The_only_sfnt_readers_in_src_are_this_fronts_and_the_shared_outline_one()
    {
        // §11.6's closing claim, in the form RE-691 corrected it to. The rule it exists to keep is
        // that no font table is parsed twice by code free to disagree about it — two
        // implementations of one binary format are each self-consistent while contradicting each
        // other about a face both fronts have to agree on. What the claim was is "exactly one
        // reader, this front's", and that was already false: FS-07 §11 (RE-937) had to read `glyf`
        // outside this project, because a scaler spells one outline two ways and the raster path
        // needs the record's own numbers.
        //
        // What is true instead, and what this census holds: there are TWO readers with disjoint
        // jobs and neither duplicates the other. This front's parses the tables a SUBSET is written
        // from — the directory, `hmtx`, `cmap`, `name`, `post`, the glyph records as bytes — and
        // hands FS-07 §11.6's members across the seam. `Rendlio.Ir`'s decodes ONE thing this front
        // never decodes, a `glyf` record's contours, and it lives in the leaf both back-ends
        // reference so that FS-07 §11's raster glyphs and FS-07 §7 row 5's PDF placeholder are one
        // record read twice rather than two decodings agreeing (the argument FS-07 §4 already made
        // for `GlyphPlacement`).
        //
        // Two sweeps, because the old one could not see the class it claimed to cover. The file
        // name is the convention and a reader called something else passes it — which is exactly
        // how `src/Rendlio.Render.Png/TrueTypeFace.cs` sat in the tree, an sfnt reader by any
        // reading, while this test was green. So the second sweep is by CONSTRUCTION: a reader has
        // to turn a four-character table tag into a comparable word, and the prose that argues all
        // of the above spells `hmtx` and `glyf` in both FS documents and in `IPdfEmitter`'s remarks
        // — which is why the needle is the construction and not the tag in the text.
        //
        // But the construction ALONE is not the class either, and RE-1225 is how that came out: a
        // four-character tag turned into a comparable word is how every tagged-chunk format is
        // read, not just sfnt. FS-07 §6's PNG decoder and FS-12 §11.2's header reader build
        // `IHDR`, `IDAT`, `tRNS`, `gAMA` exactly the way this front builds `head` and `hmtx`, and
        // the shape needle called both of them a third sfnt reader. So the sweep reads the tag
        // the construction spells and asks whether it names an sfnt TABLE — the discriminator the
        // shape cannot carry, and a set the format closes rather than this tree.
        //
        // The narrowing costs nothing the shape needle was buying, because the shape needle still
        // runs: every file it matches has to yield a tag to TableTagLiteral, so a spelling the
        // extractor cannot read reddens here instead of silently classifying a font reader as a
        // chunk reader. Teach the extractor the spelling; never narrow the needle to fit it.
        string[] byName = ReadersUnderSrc(path => Path.GetFileName(path).StartsWith("Sfnt", StringComparison.Ordinal));
        string[] tagBuilders = ReadersUnderSrc(path => TableTagConstruction().IsMatch(File.ReadAllText(path)));
        string[] byConstruction = [.. tagBuilders.Where(path => TagsIn(path).Any(SfntTableTags.Contains))];

        byName.ShouldNotBeEmpty("this project's own sfnt reader has been renamed away from Sfnt*");
        byConstruction.ShouldNotBeEmpty("no file in src/ builds a table tag any more; the needle has gone stale");

        foreach (string builder in tagBuilders)
        {
            TagsIn(builder).ShouldNotBeEmpty(
                $"{builder} builds a four-character tag in a spelling TableTagLiteral cannot read, "
                + "so this sweep cannot tell an sfnt table from a container's chunk type in it. "
                + "Teach the extractor that spelling rather than narrowing the needle to fit.");
        }

        foreach (string reader in byName.Concat(byConstruction).Distinct(StringComparer.Ordinal))
        {
            (reader.StartsWith("src/Rendlio.Text/", StringComparison.Ordinal)
                || string.Equals(reader, SharedOutlineReader, StringComparison.Ordinal))
                .ShouldBeTrue(
                    $"a third sfnt reader has appeared in src/: {reader}. FS-06 §11.6 admits this "
                    + $"front's and {SharedOutlineReader}, and a font table parsed a third time is "
                    + "two implementations free to disagree about one face.");
        }

        // And the shared one is where §11.6 says it is, rather than merely somewhere allowed: it is
        // in a leaf both emitters reference, which is the whole of why it can be shared at all.
        byConstruction.ShouldContain(SharedOutlineReader);

        // Third sweep, and the one neither of the two above can take. Their allow-rule is a path —
        // "under src/Rendlio.Text/" — which was a proxy for "the subset reader, and it decodes no
        // contour". RE-1003 retired that proxy by putting a contour decoder there: permitted by
        // construction, so both sweeps stayed green on a tree that had stopped meeting §11.6's
        // rule, and the census could not see the very thing it exists to watch. What separates a
        // contour decoder from a table reader is that it reads TrueType's on-curve flag, the bit
        // that turns a glyph's points into curve commands — so that is the needle, and the
        // admitted set is named file by file.
        ReadersUnderSrc(path => ContourWalk().IsMatch(File.ReadAllText(path))).ShouldBe(
            ContourDecoders,
            "the set of files under src/ that decode a `glyf` record's contours has moved. FS-06 "
            + "§11.6 admits exactly these three, two of which are OPEN-19's recorded residual; a "
            + "fourth is one binary format implemented a third time, and a removal is RE-1017's "
            + "fold — which retires this sweep, OPEN-19 and ContourDecoderAgreementTests together.");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(2)]
    [InlineData(0)]
    public void The_handed_over_advance_lands_FS07_4s_pen_on_the_shaped_advance(int writtenDecimals)
    {
        // §11.6's member is only worth handing over if §4's rule is exact with it, so this is that
        // rule as arithmetic, on the real face: Carlito kerns A before V by −89 design units, so
        // the shaped advance and the font's advance are two different numbers and the adjustment
        // has real work to do.
        //
        // A viewer advances by (w − t)/1000 × size, where w is the /W entry and t the TJ
        // adjustment. §4 sets t = (nominalAdvance − adv_k) × 1000 / size with nominalAdvance taken
        // from the written w, so the pen lands exactly on adv_k.
        //
        // Theoried over three spellings of w because §4 deliberately fixes none: the requirement is
        // that the written number and the corrected-against number are one number, and a test tied
        // to a digit count would be pinning a constant the FS does not state. Two decimals is
        // coarser than any emitter would choose and zero is absurd; both still land the pen, which
        // is what "one number" buys.
        const double sizePt = 11.0;
        double advK = (CarlitoTables.AdvanceA + CarlitoTables.KernAV) * sizePt / CarlitoTables.UnitsPerEm;

        double written = WidthEntry(CarlitoTables.AdvanceA, writtenDecimals);
        double nominal = written * sizePt / 1000.0;
        double adjustment = (nominal - advK) * 1000.0 / sizePt;

        adjustment.ShouldNotBe(0.0, "the whole rule is vacuous if it is");
        ((written - adjustment) / 1000.0 * sizePt).ShouldBe(advK, tolerance: 1e-12);
    }

    [Fact]
    public void Deriving_the_adjustment_from_the_exact_quotient_leaves_the_pen_off()
    {
        // Why §4 says "the number written into /W, not the exact quotient it came from". A viewer
        // only ever sees the written value, so an emitter that corrected against the quotient would
        // leave every glyph off by the difference — the same sign for one gid every time, so it
        // accumulates along a run rather than cancelling.
        //
        // Reachable on any face whose em does not divide 1000, which is most of them: Carlito's is
        // 2048, so `1185 × 1000 / 2048` is 578.61328125 and no finite spelling an emitter picks is
        // obliged to be that.
        const double sizePt = 11.0;
        double advK = (CarlitoTables.AdvanceA + CarlitoTables.KernAV) * sizePt / CarlitoTables.UnitsPerEm;

        double written = WidthEntry(CarlitoTables.AdvanceA, decimals: 4);
        double exact = CarlitoTables.AdvanceA * 1000.0 / CarlitoTables.UnitsPerEm;

        written.ShouldNotBe(exact, "otherwise this face cannot show the difference at all");

        double wrong = (exact * sizePt / 1000.0 - advK) * 1000.0 / sizePt;

        ((written - wrong) / 1000.0 * sizePt).ShouldNotBe(advK);
    }

    [Fact]
    public void An_em_of_1000_needs_no_spelling_decision_at_all()
    {
        // The class of faces the design-unit choice is for, and the one where §4's unfixed spelling
        // costs nothing: glyph space is 1/1000 of text space, so a face whose em is already 1000
        // has /W entries that are the integers its hmtx holds — no scaling, no rounding, nothing to
        // choose. Pre-scaling in FS-06 would have sent those integers through a division and a
        // multiplication in binary floating point to arrive back at themselves.
        foreach (int advance in (int[])[0, 1, 500, 1185, 65535])
        {
            WidthEntry(advance, decimals: 4, unitsPerEm: 1000).ShouldBe((double)advance);
            WidthEntry(advance, decimals: 0, unitsPerEm: 1000).ShouldBe((double)advance);
        }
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

    /// <summary>
    /// FS-07 §4's <c>/W</c> entry for one design-unit advance — <c>advance × 1000 / unitsPerEm</c>,
    /// as an emitter would write it at some finite precision.
    /// </summary>
    /// <remarks>
    /// This file's own reading of the clause, in the shape <see cref="Tag"/> already uses for
    /// §11.5: computed from the prose so that agreement with an emitter is agreement about the FS
    /// rather than a capture of either. <paramref name="decimals"/> is a parameter and not a
    /// constant on purpose — §4 fixes the derivation and the <em>one-number</em> rule and expressly
    /// leaves the spelling to the emitter, so a helper that hard-coded a digit count would be
    /// asserting something the FS does not say. The midpoint rule is likewise the caller's and is
    /// not exercised: nothing here depends on which way a tie goes.
    /// </remarks>
    /// <param name="advance">The advance in font design units.</param>
    /// <param name="decimals">How many decimal places the emitter writes.</param>
    /// <param name="unitsPerEm">The face's em square.</param>
    /// <returns>The <c>/W</c> entry as written.</returns>
    private static double WidthEntry(
        int advance,
        int decimals,
        int unitsPerEm = CarlitoTables.UnitsPerEm) =>
        Math.Round(advance * 1000.0 / unitsPerEm, decimals);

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
    /// How a reader turns a four-character sfnt table tag into a <see cref="uint"/> — the one
    /// construction no prose about font tables performs. Both spellings the tree uses: the shift
    /// over a char literal, and a four-letter UTF-8 literal compared against the bytes.
    /// </summary>
    /// <remarks>
    /// <b>The limit is a known one rather than an assumed absence.</b> A reader spelling its tags as
    /// bare hex (<c>0x676C7966</c>), or building the word from a <c>string</c> at run time, would
    /// pass this needle — no construction recognises every way of writing four bytes. What keeps
    /// that a recorded ceiling instead of a hole is that FS-06 §11.6 states the claim in words as
    /// well, and that this sweep is strictly stronger than the file-name one beside it, which is how
    /// <c>src/Rendlio.Render.Png/TrueTypeFace.cs</c> sat in the tree unseen. Whitespace and the
    /// cast's spelling are tolerated because those are the variations a formatter or a preference
    /// produces on one construction.
    /// </remarks>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\(\s*uint\s*\)\s*'[A-Za-z]'\s*<<\s*24|""[A-Za-z]{4}""u8", RegexOptions.CultureInvariant)]
    private static partial Regex TableTagConstruction();

    /// <summary>
    /// The same construction, read rather than merely recognised: the four characters a tag word is
    /// built from, in the two spellings the tree uses.
    /// </summary>
    /// <remarks>
    /// <b>Why the tag and not only the shape.</b> Every tagged-chunk format is read this way — a
    /// PNG chunk type is four ASCII bytes in a big-endian word exactly as an sfnt table tag is — so
    /// the shape alone cannot say whether a file reads a FONT. The characters can: <c>head</c> is a
    /// table and <c>IHDR</c> is not, and which four-letter words name sfnt tables is closed by the
    /// format rather than by this tree. The shape needle above still decides WHICH files this is
    /// run over, so a spelling this pattern cannot read is a failure rather than a silent
    /// reclassification.
    /// <para>
    /// The first alternative is written for the one spelling every tag constant in <c>src/</c>
    /// currently uses, the shifts in descending order with the last character unshifted, and
    /// tolerant of whitespace because that is what a formatter varies. The character classes are
    /// deliberately wide — <c>OS/2</c> and <c>CFF&#160;</c> are real tags whose third and fourth
    /// characters are not letters.
    /// </para>
    /// </remarks>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(
        @"\(\s*\(\s*uint\s*\)\s*'(?<a>[^'\\])'\s*<<\s*24\s*\)\s*\|\s*"
        + @"\(\s*\(\s*uint\s*\)\s*'(?<b>[^'\\])'\s*<<\s*16\s*\)\s*\|\s*"
        + @"\(\s*\(\s*uint\s*\)\s*'(?<c>[^'\\])'\s*<<\s*8\s*\)\s*\|\s*'(?<d>[^'\\])'"
        + @"|""(?<tag>[A-Za-z]{4})""u8",
        RegexOptions.CultureInvariant)]
    private static partial Regex TableTagLiteral();

    /// <summary>
    /// The four-character words that name an sfnt table or an sfnt version, so that a file building
    /// one of them is reading a font rather than some other tagged-chunk container.
    /// </summary>
    /// <remarks>
    /// The OpenType table registry plus the four version words a wrapper can carry. Generous on
    /// purpose: the set decides what counts as a font reader, so a table this tree does not read
    /// today has to be in it for a future reader of that table to be caught. <b>The recorded
    /// ceiling</b>, in the same sense as the needles': a reader of a tag outside the registry —
    /// a private or vendor table — escapes, and FS-06 §11.6 states the rule in words for that case
    /// the way it does for every other limit here.
    /// </remarks>
    private static readonly HashSet<string> SfntTableTags = new(StringComparer.Ordinal)
    {
        // sfnt wrappers and version words.
        "OTTO", "true", "ttcf", "typ1", "wOFF", "wOF2",

        // Required and common tables.
        "cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf",
        "loca", "prep", "gasp", "CFF ", "CFF2", "VORG", "SVG ", "EBDT", "EBLC", "EBSC", "CBDT",
        "CBLC", "sbix", "BASE", "GDEF", "GPOS", "GSUB", "JSTF", "MATH", "avar", "cvar", "fvar",
        "gvar", "HVAR", "MVAR", "STAT", "VVAR", "COLR", "CPAL", "DSIG", "hdmx", "kern", "LTSH",
        "MERG", "meta", "PCLT", "VDMX", "vhea", "vmtx",

        // Apple-flavoured tables an sfnt can carry.
        "acnt", "ankr", "bdat", "bhed", "bloc", "bsln", "fdsc", "feat", "fmtx", "fond", "gcid",
        "just", "lcar", "ltag", "mort", "morx", "opbd", "prop", "trak", "xref", "Zapf",
    };

    /// <summary>Every four-character tag word a file builds, in file order.</summary>
    /// <param name="path">A repo-relative path under <c>src/</c>.</param>
    /// <returns>The tags, which is empty when the file builds none this extractor can read.</returns>
    private static string[] TagsIn(string path) =>
    [
        .. TableTagLiteral()
            .Matches(File.ReadAllText(Path.Combine(TextRepoPaths.Root, path.Replace('/', Path.DirectorySeparatorChar))))
            .Select(match => match.Groups["tag"].Success
                ? match.Groups["tag"].Value
                : string.Concat(
                    match.Groups["a"].Value,
                    match.Groups["b"].Value,
                    match.Groups["c"].Value,
                    match.Groups["d"].Value)),
    ];

    /// <summary>
    /// How code that decodes a <c>glyf</c> record's contours gives itself away: it names TrueType's
    /// on-curve flag. Two spellings, and <b>case-insensitively</b> — this tree's <c>OnCurve</c>,
    /// the format's own <c>ON_CURVE_POINT</c>, and every casing of either.
    /// </summary>
    /// <remarks>
    /// <b>Why the flag and not the tag.</b> A table reader and a contour decoder both spell
    /// <c>glyf</c>; only the decoder has to sort a point on the curve from a point off it, because
    /// that is what turns a record's coordinates into <c>L</c>s and <c>C</c>s. So this needle
    /// separates the two classes the tag needle above cannot, which is the separation §11.6's rule
    /// is actually about.
    /// <para>
    /// <b><see cref="RegexOptions.IgnoreCase"/> is load-bearing, not tidiness.</b> Without it the
    /// needle is <c>OnCurve</c> in one casing, and a decoder writing <c>bool onCurve = …</c> — the
    /// idiomatic C# casing for a local, and one both decoders in this tree already use beside their
    /// PascalCase members — is invisible to the sweep. Measured (RE-691 round 3): a fourth contour
    /// decoder added under <c>src/Rendlio.Text/</c> passed this census when it spelled the flag
    /// <c>onCurve</c> and failed it when it spelled it <c>OnCurve</c>, one character of casing being
    /// the whole difference between the guard firing and the guard not existing. The casing of a
    /// local is not a property §11.6 can depend on.
    /// </para>
    /// <para>
    /// <b>The limit is a known one rather than an assumed absence</b>, exactly as for the tag
    /// needle: a decoder testing the bit bare (<c>(flags &amp; 1) != 0</c>) and naming it nothing at
    /// all would still pass, and that is the whole of the recorded ceiling. What does <b>not</b>
    /// close it is the sweep beside this one — that was claimed here and it is false. A fourth
    /// decoder does have to build a table tag to find <c>glyf</c>, and the tag sweep does match it,
    /// but the tag sweep's allow-rule is the path <c>src/Rendlio.Text/</c>, so it admits anything
    /// placed exactly where RE-1003 placed the third decoder and rejects nothing. The backstop is
    /// FS-06 §11.6 stating the claim in words, and this needle's own breadth.
    /// </para>
    /// </remarks>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"OnCurve|ON_CURVE", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ContourWalk();

    /// <summary>Every <c>.cs</c> file under <c>src/</c> a predicate calls an sfnt reader.</summary>
    /// <remarks>
    /// Build output is skipped: <c>src/*/bin</c> and <c>src/*/obj</c> sit under the walked root and
    /// carry generated <c>.cs</c> — assembly attributes, the regex source generator's output.
    /// Nothing generated matches either recogniser today, so this changes no verdict; but a census
    /// whose scope is whatever the last build happened to leave behind is one that depends on the
    /// machine it runs on, and §11.6's claim is about the tree.
    /// </remarks>
    /// <param name="isReader">The recogniser, called with the file's absolute path.</param>
    /// <returns>Repo-relative paths, ordinal order.</returns>
    private static string[] ReadersUnderSrc(Func<string, bool> isReader) =>
    [
        .. Directory
            .EnumerateFiles(Path.Combine(TextRepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(static path => !Segments(path).Contains("bin") && !Segments(path).Contains("obj"))
            .Where(isReader)
            .Select(path => Path.GetRelativePath(TextRepoPaths.Root, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>A path's directory segments, under either separator.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The segments.</returns>
    private static string[] Segments(string path) =>
        path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);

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
