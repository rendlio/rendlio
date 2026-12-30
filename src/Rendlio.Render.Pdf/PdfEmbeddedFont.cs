using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// One embedded font as FS-07 §4 writes it — the values of the Type0/CIDFontType2 object pair
/// that are <em>derived</em> from <see cref="IPdfEmitter.EmbedFont"/>'s arguments: the
/// <c>/BaseFont</c> name, the <c>/W</c> array, the <c>CIDSet</c> bits, the <c>ToUnicode</c> CMap
/// and, for the <c>TJ</c> rule, the nominal advance a viewer applies to each glyph by itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a pure type, and why it names no PdfSharp type.</b> Everything here is arithmetic and
/// text over the values FS-06 §11.6 hands over, and none of it needs a PDF object model — so the
/// whole of <c>F-PDF-embed-subset</c> and <c>F-PDF-tounicode</c> that is <em>ours</em> is testable
/// and byte-pinnable without the library FS-07 §2 assigns the object layer to.
/// <see cref="PdfSharpEmitter"/> wraps one of these in six dictionaries and streams (ADR-001
/// Addendum A §A.6, instruction 1) and adds nothing to them; the test project's content-stream
/// harness drives <see cref="PdfContentWriter.TextRun"/> through one with no document at all. Same
/// division, and the same reason, as <see cref="PdfOutputIntent"/>.
/// </para>
/// <para>
/// <b><c>BaseFont</c> is composed here and nowhere else.</b> FS-06 §11.5 spells the embedded name
/// <c>TAG+Family</c>. The tag is handed over rather than derived — ADR-001 Addendum A §A.6
/// instruction 3, because a tag derived twice is two tags and that is swap criterion 3 — and the
/// family is the IR's own <c>fonts[].family</c>, which is why <see cref="IPdfEmitter.EmbedFont"/>
/// takes the <see cref="IrFont"/> record. The Type0 dictionary, the CIDFont dictionary and the
/// descriptor's <c>/FontName</c> all read <see cref="BaseFont"/>, so the three cannot disagree.
/// </para>
/// <para>
/// <b>The <c>/W</c> spelling, and why the nominal advance reads the written value.</b> FS-07 §4
/// derives a <c>/W</c> entry as <c>advance × 1000 / unitsPerEm</c> and deliberately fixes no digit
/// count for it — only that <c>nominalAdvance</c> is computed from <em>the number written</em>, not
/// from the exact quotient, because a viewer advances by what <c>/W</c> says. This emitter's
/// spelling is <see cref="PdfOperands.Coordinate"/>'s contract: round half-to-even at
/// <see cref="PdfOperands.CoordinateDecimals"/> places on the binary64 quotient, shortest round-trip
/// digits, no exponent. §4 names the case a digit count alone leaves open — for a 2048-em face the
/// quotient's fractional part is a multiple of 1/256, so <c>k/256 × 10^4</c> is an exact
/// four-decimal midpoint whenever <c>k ≡ 8 (mod 16)</c> — and half-to-even answers it the same way
/// on every host. <see cref="WidthEntry"/> is the one place the rounding happens;
/// <see cref="Width"/> hands back that rounded value and <see cref="NominalAdvancePt"/> scales it,
/// so the two readings §4 requires to be one number are one number by construction.
/// </para>
/// <para>
/// <b>The descriptor's metrics are the face's own.</b> A <c>FontDescriptor</c> requires
/// <c>FontBBox</c>, <c>ItalicAngle</c>, <c>Ascent</c>, <c>Descent</c>, <c>CapHeight</c> and
/// <c>StemV</c> (ISO 32000-1 table 122). FS-06 §11.6 reads them out of the font and hands them over in
/// design units; here they become the thousandths of the em that a PDF counts in. <see cref="Flags"/>
/// is written from what this side knows by itself: the encoding is glyph-indexed, so the font is
/// <em>symbolic</em> (ISO 32000-1 §9.8.2), and <see cref="IrFont.Italic"/> sets the italic bit.
/// Rendering reads none of it, because the glyphs come from the embedded program. A viewer that sizes
/// a selection or sorts the lines of copied text does.
/// </para>
/// <para>
/// <b>Determinism by construction.</b> Nothing here sorts. FS-06 §11.6 hands over the gids
/// ascending and the <c>gid → unicode</c> map enumerating ascending by gid; the constructor
/// <em>checks</em> that rather than restoring it, so a handoff that broke the contract is refused
/// instead of being silently reordered into a different file (FS-00 §3 R4).
/// </para>
/// </remarks>
internal sealed class PdfEmbeddedFont
{
    /// <summary>FS-06 §11.5's tag length: six letters.</summary>
    internal const int SubsetTagLength = 6;

    /// <summary>
    /// ISO 32000-1 §9.8.2's <c>Symbolic</c> flag (bit 3). Set on every font this emitter embeds:
    /// with <c>Identity-H</c> the character codes are glyph indices, which is not "the Adobe
    /// standard Latin character set" the <c>Nonsymbolic</c> flag would assert.
    /// </summary>
    internal const int SymbolicFlag = 4;

    /// <summary>ISO 32000-1 §9.8.2's <c>Italic</c> flag (bit 7), set from <see cref="IrFont.Italic"/>.</summary>
    internal const int ItalicFlag = 64;

    /// <summary>
    /// The most <c>bfchar</c> entries one <c>beginbfchar</c>/<c>endbfchar</c> section holds — the
    /// Adobe CMap specification's limit, which a CMap writer chunks by rather than exceeds.
    /// </summary>
    internal const int CMapEntriesPerSection = 100;

    /// <summary>
    /// <c>.notdef</c>: the glyph FS-06 §6 step 7 draws for a character no available font covers,
    /// id 0 in every sfnt and retained in every subset (FS-06 §11.1). ISO 19005-2 §6.2.11.8 forbids
    /// a PDF/A-2b document from <em>referencing</em> it, which FS-07 §7 row 5 answers by drawing
    /// <see cref="NotdefOutline"/> instead of showing this code.
    /// </summary>
    internal const ushort NotdefGid = 0;

    /// <summary>The sentence every diagnostic about <see cref="SubsetBytes"/>' outline tables ends with.</summary>
    /// <remarks>
    /// <b>These diagnostics are about a bug, never about content.</b> A subset whose outline tables
    /// are malformed cannot have come from FS-06 §11, which writes them; it is a corrupt handoff or
    /// a wiring fault, and FS-00 §10 reserves an exception for exactly that — a bug, exit 5. A
    /// damaged font of the user's never gets here: FS-06 §1 refuses it before it is used.
    /// </remarks>
    private const string OutlineProvenance =
        "The bytes come from FS-07 §1's EmbedFont handoff, which FS-06 §11 fills with a subset it "
        + "wrote itself, so this is a corrupt handoff or a wiring fault rather than anything the "
        + "document contains.";

    /// <summary>The <c>/CIDSystemInfo</c> a <c>ToUnicode</c> CMap names, and the <c>/CMapName</c> that goes with it.</summary>
    private const string CMapHeader =
        "/CIDInit /ProcSet findresource begin\n"
        + "12 dict begin\n"
        + "begincmap\n"
        + "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"
        + "/CMapName /Adobe-Identity-UCS def\n"
        + "/CMapType 2 def\n"
        + "1 begincodespacerange\n"
        + "<0000> <FFFF>\n"
        + "endcodespacerange\n";

    private const string CMapFooter =
        "endcmap\n"
        + "CMapName currentdict /CMap defineresource pop\n"
        + "end\n"
        + "end\n";

    /// <summary>The written <c>/W</c> value per retained gid — <see cref="WidthEntry"/> of its advance.</summary>
    private readonly Dictionary<ushort, double> _widths;

    private readonly IReadOnlyDictionary<ushort, string> _gidToUnicode;

    /// <summary>
    /// <see cref="SubsetBytes"/>' outline tables, read on the first call to
    /// <see cref="NotdefOutline"/> and not before: a document that draws no missing glyph never
    /// touches them.
    /// </summary>
    private SfntGlyphOutlines? _outlines;

    /// <summary>
    /// Derives everything FS-07 §4 writes for one font from FS-06 §11.6's handoff.
    /// </summary>
    /// <param name="font">The <c>fonts[]</c> record the subset belongs to.</param>
    /// <param name="subsetBytes">The subset font file, embedded verbatim.</param>
    /// <param name="subsetTag">FS-06 §11.5's six-letter tag.</param>
    /// <param name="usedGids">The retained gids, ascending.</param>
    /// <param name="gidToUnicode">Gid to cluster string, enumerating ascending by gid.</param>
    /// <param name="gidToAdvance">The face's advance per retained gid, in design units.</param>
    /// <param name="unitsPerEm">The em those advances are measured in.</param>
    /// <param name="glyphCount">The subset program's <c>maxp.numGlyphs</c> — the extent of <see cref="CidSet"/>.</param>
    /// <param name="synthetic">
    /// What FS-06 §14 leaves this back-end to synthesise for the font (FS-06 §11.6). Nothing here
    /// validates it: every combination is meaningful, including <see cref="SyntheticStyle.None"/>,
    /// which is what every font of every document written before RE-1150 carried.
    /// </param>
    /// <param name="descriptor">What the font descriptor states about the program, in design units.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The subset is empty; the tag is not six letters <c>A</c>–<c>Z</c>; the gid list is empty,
    /// not ascending or repeats a gid; a retained gid has no advance; the unicode map names a gid
    /// outside the retained set, enumerates out of order or carries an empty string.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="unitsPerEm"/> is zero, or <paramref name="glyphCount"/> is zero or does not
    /// cover every retained gid.
    /// </exception>
    internal PdfEmbeddedFont(
        IrFont font,
        ReadOnlyMemory<byte> subsetBytes,
        string subsetTag,
        IReadOnlyList<ushort> usedGids,
        IReadOnlyDictionary<ushort, string> gidToUnicode,
        IReadOnlyDictionary<ushort, ushort> gidToAdvance,
        ushort unitsPerEm,
        ushort glyphCount,
        SyntheticStyle synthetic,
        FontDescriptorFacts descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(subsetTag);
        ArgumentNullException.ThrowIfNull(usedGids);
        ArgumentNullException.ThrowIfNull(gidToUnicode);
        ArgumentNullException.ThrowIfNull(gidToAdvance);

        if (subsetBytes.IsEmpty)
        {
            throw new ArgumentException(
                "The subset font file is empty. FS-06 §11.2 retains glyf, loca, head, hhea, hmtx, "
                + "maxp, cmap, name, post and OS/2, so a real handoff is never zero bytes.",
                nameof(subsetBytes));
        }

        if (subsetTag.Length != SubsetTagLength || subsetTag.Any(static letter => letter is < 'A' or > 'Z'))
        {
            throw new ArgumentException(
                $"'{subsetTag}' is not an FS-06 §11.5 subset tag: six letters A–Z, each "
                + "char('A' + byte mod 26) of the content digest.",
                nameof(subsetTag));
        }

        if (unitsPerEm == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(unitsPerEm),
                unitsPerEm,
                "head.unitsPerEm is the divisor of every /W entry (FS-07 §4) and FS-06 §1 step 1 "
                + "refuses a face that declares zero, so a zero here is a broken handoff.");
        }

        if (glyphCount == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(glyphCount),
                glyphCount,
                "maxp.numGlyphs is the extent of the CIDSet (FS-07 §7 row 6, ISO 19005-2 "
                + "§6.2.11.4.2) and a font program defines at least .notdef, so a zero here is a "
                + "broken handoff.");
        }

        if (usedGids.Count == 0)
        {
            throw new ArgumentException(
                "The retained gid set is empty. FS-06 §11.1 retains gid 0 always, so even a face "
                + "nothing drew in hands over [0].",
                nameof(usedGids));
        }

        if (usedGids[^1] >= glyphCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(glyphCount),
                glyphCount,
                $"The handoff retains gid {usedGids[^1]} and states maxp.numGlyphs = {glyphCount}, "
                + "so a retained gid is outside the program that is supposed to define it. FS-06 "
                + "§11.3 keeps the face's original ids, which is what makes the two numbers "
                + "comparable at all — and a CIDSet written to this count would not list every "
                + "drawn glyph.");
        }

        _widths = new Dictionary<ushort, double>(usedGids.Count);
        for (int index = 0; index < usedGids.Count; index++)
        {
            ushort gid = usedGids[index];
            if (index > 0 && gid <= usedGids[index - 1])
            {
                throw new ArgumentException(
                    $"The retained gid set is not strictly ascending at index {index} (gid {gid} after "
                    + $"{usedGids[index - 1]}). FS-06 §11.5 hands it over ascending and without "
                    + "repeats, and the CIDSet and /W array are written in that order without sorting.",
                    nameof(usedGids));
            }

            if (!gidToAdvance.TryGetValue(gid, out ushort advance))
            {
                throw new ArgumentException(
                    $"Retained gid {gid} has no advance. FS-06 §11.6 makes the gid → advance map "
                    + "total over the retained set, so every drawn glyph has a /W entry (FS-07 §4).",
                    nameof(gidToAdvance));
            }

            _widths[gid] = WidthEntry(advance, unitsPerEm);
        }

        int previous = -1;
        foreach ((ushort gid, string text) in gidToUnicode)
        {
            if (!_widths.ContainsKey(gid))
            {
                throw new ArgumentException(
                    $"The gid → unicode map names gid {gid}, which is not in the retained set. A "
                    + "ToUnicode entry for a glyph the subset does not carry is text no cluster drew "
                    + "(FS-06 §11.6).",
                    nameof(gidToUnicode));
            }

            if (gid <= previous)
            {
                throw new ArgumentException(
                    $"The gid → unicode map does not enumerate ascending by gid ({gid} after "
                    + $"{previous}). FS-06 §11.6 orders it, and the ToUnicode CMap is written in "
                    + "that order without sorting (FS-00 §3 R4).",
                    nameof(gidToUnicode));
            }

            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException(
                    $"The gid → unicode map maps gid {gid} to an empty string. A cluster's string is "
                    + "never empty (FS-06 §6.6), and a bfchar to nothing would extract as nothing.",
                    nameof(gidToUnicode));
            }

            previous = gid;
        }

        Font = font;
        SubsetBytes = subsetBytes;
        SubsetTag = subsetTag;
        UsedGids = usedGids;
        UnitsPerEm = unitsPerEm;
        GlyphCount = glyphCount;
        Synthetic = synthetic;
        IsCff = descriptor.IsCff;
        FontBBox = string.Create(
            CultureInfo.InvariantCulture,
            $"[{Outward(descriptor.XMin, -1)} {Outward(descriptor.YMin, -1)} {Outward(descriptor.XMax, 1)} {Outward(descriptor.YMax, 1)}]");
        ItalicAngle = PdfOperands.Coordinate(descriptor.ItalicAngle);
        Ascent = Thousandths(descriptor.Ascent);
        Descent = Thousandths(descriptor.Descent);
        CapHeight = descriptor.CapHeight is { } capHeight ? Thousandths(capHeight) : null;
        StemV = Thousandths(descriptor.StemV);
        _gidToUnicode = gidToUnicode;
        BaseFont = subsetTag + "+" + font.Family;
    }

    /// <summary>The <c>fonts[]</c> record this font embeds.</summary>
    internal IrFont Font { get; }

    /// <summary>
    /// The subset font file, exactly as handed over — the data of the <c>FontFile2</c> stream, or of
    /// the <c>FontFile3</c> one for a program with <c>CFF&#160;</c> outlines.
    /// </summary>
    internal ReadOnlyMemory<byte> SubsetBytes { get; }

    /// <summary>FS-06 §11.5's tag.</summary>
    internal string SubsetTag { get; }

    /// <summary>The retained gids, ascending — the domain of <see cref="Width"/> and the bits of <see cref="CidSet"/>.</summary>
    internal IReadOnlyList<ushort> UsedGids { get; }

    /// <summary>The em the handoff's advances were measured in.</summary>
    internal ushort UnitsPerEm { get; }

    /// <summary>The subset program's <c>maxp.numGlyphs</c> — the extent of <see cref="CidSet"/>.</summary>
    internal ushort GlyphCount { get; }

    /// <summary>
    /// What FS-06 §14 leaves this back-end to synthesise for the font, from the handoff (FS-06
    /// §11.6). Read by <c>PdfContentWriter</c>'s text row and by nothing else here: it changes how
    /// the glyphs are drawn, never what is embedded — the font program is the face that was
    /// resolved, and its descriptor describes that face.
    /// </summary>
    internal SyntheticStyle Synthetic { get; }

    /// <summary>
    /// FS-06 §11.5's <c>TAG+Family</c> — the value of <c>/BaseFont</c> on both font dictionaries and
    /// of <c>/FontName</c> on the descriptor, as text.
    /// </summary>
    internal string BaseFont { get; }

    /// <summary>
    /// <see cref="BaseFont"/> as a PDF name token without its leading slash: ISO 32000-1 §7.3.5's
    /// <c>#xx</c> escapes for every byte outside the regular printable range, for <c>#</c> itself
    /// and for the delimiters — so a family with a space in it, or one outside ASCII, survives as
    /// one name and decodes back to <see cref="BaseFont"/> in a reader.
    /// </summary>
    internal string BaseFontName => NameToken(BaseFont);

    /// <summary>
    /// The page resource name FS-07 §4's row spells <c>/F&lt;id&gt;</c>, without its slash.
    /// </summary>
    internal string ResourceName => "F" + Font.Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The descriptor's <c>/Flags</c>: <see cref="SymbolicFlag"/> always, plus
    /// <see cref="ItalicFlag"/> when the IR says the italic face was used.
    /// </summary>
    internal int Flags => SymbolicFlag | (Font.Italic ? ItalicFlag : 0);

    /// <summary>
    /// Whether the program's outlines are charstrings. ISO 32000-1 table 126 then wants a CIDFontType0
    /// with the program under <c>FontFile3</c> as <c>/OpenType</c>; <c>FontFile2</c> is TrueType's.
    /// </summary>
    internal bool IsCff { get; }

    /// <summary>The descriptor's <c>/FontBBox</c>, brackets included: whole thousandths of the em, rounded outwards.</summary>
    internal string FontBBox { get; }

    /// <summary>Its <c>/ItalicAngle</c> in degrees, as the operand text.</summary>
    internal string ItalicAngle { get; }

    /// <summary>Its <c>/Ascent</c>, in thousandths of the em.</summary>
    internal int Ascent { get; }

    /// <summary>Its <c>/Descent</c>, negative.</summary>
    internal int Descent { get; }

    /// <summary>Its <c>/CapHeight</c>, or <see langword="null"/> for a face without Latin capitals, which needs none.</summary>
    internal int? CapHeight { get; }

    /// <summary>Its <c>/StemV</c>; 0 says "not known" (ISO 32000-2 table 120).</summary>
    internal int StemV { get; }

    /// <summary>The <c>gid → unicode</c> map the CMap is written from, in its own order.</summary>
    internal IReadOnlyDictionary<ushort, string> GidToUnicode => _gidToUnicode;

    /// <summary>
    /// FS-07 §4 item 1: the <c>/W</c> value for one advance — <c>advance × 1000 / unitsPerEm</c>,
    /// rounded the way <see cref="PdfOperands.Coordinate"/> rounds, so that the value this returns
    /// and the operand text that value spells are the same number.
    /// </summary>
    /// <param name="advance">The face's advance for the gid, in design units.</param>
    /// <param name="unitsPerEm">The face's em.</param>
    /// <returns>The value that is written into <c>/W</c>.</returns>
    internal static double WidthEntry(ushort advance, ushort unitsPerEm) =>
        Math.Round(advance * 1000.0 / unitsPerEm, PdfOperands.CoordinateDecimals, MidpointRounding.ToEven);

    /// <summary>The <c>/W</c> value written for a retained gid.</summary>
    /// <param name="gid">The glyph id.</param>
    /// <returns>The value, as <see cref="WidthEntry"/> produced it.</returns>
    /// <exception cref="InvalidOperationException">
    /// The gid is not in the retained set: the run names a glyph the subset does not carry, which is
    /// FS-06 §11.1's union having missed a used glyph — an upstream defect, refused here rather than
    /// drawn as whatever the font has at that id.
    /// </exception>
    internal double Width(ushort gid) => _widths.TryGetValue(gid, out double width)
        ? width
        : throw new InvalidOperationException(
            $"gid {gid} is not in the retained set of {BaseFont}. FS-06 §11.1 subsets over the "
            + "union of every gid the document's runs use, so a run naming a glyph the subset does "
            + "not carry is a broken handoff, not a glyph to draw.");

    /// <summary>
    /// FS-07 §4 item 2: <c>nominalAdvance</c> for a glyph at a size — <c>w_gid × size / 1000</c>,
    /// with <c>w_gid</c> the value <see cref="Width"/> was written as. It is the advance a viewer
    /// applies by itself after showing the glyph, and the quantity a <c>TJ</c> adjustment corrects.
    /// </summary>
    /// <param name="gid">The glyph id.</param>
    /// <param name="sizePt">The run's em size, pt.</param>
    /// <returns>The advance in points.</returns>
    /// <exception cref="InvalidOperationException">The gid is not in the retained set — see <see cref="Width"/>.</exception>
    internal double NominalAdvancePt(ushort gid, double sizePt) => Width(gid) * sizePt / 1000.0;

    /// <summary>
    /// FS-07 §7 row 5's geometry: gid 0's outline out of <see cref="SubsetBytes"/>' own
    /// <c>glyf</c> record, at a run's size, with the glyph origin at (0, 0) and y down (FS-00 §6).
    /// </summary>
    /// <param name="sizePt">The run's em size, pt.</param>
    /// <returns>
    /// The outline as FS-08 §3.1's <c>M</c>/<c>L</c>/<c>C</c>/<c>Z</c>, non-zero winding — or
    /// <see langword="null"/> for a <c>.notdef</c> with no contours, a face whose placeholder draws
    /// nothing and which the raster back-end draws as nothing too.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">The subset carries no outlines, or its outline tables are malformed.</exception>
    /// <remarks>
    /// <para>
    /// <b>This is not a second sfnt reader.</b> <see cref="SfntGlyphOutlines"/> is the one that
    /// FS-07 §11 rasterises every PNG glyph through, homed in <c>Rendlio.Ir</c> — the leaf both
    /// back-ends already reference — precisely so that this row's "identical geometry" is one
    /// record read twice rather than two decodings agreeing. FS-06 §11.6's argument against a
    /// reader on this side is about <c>Rendlio.Text</c>, which FS-07 §1 forbids this assembly to
    /// reference; <c>Rendlio.Ir</c> is one of the two assemblies it names.
    /// </para>
    /// <para>
    /// <b>Read out of the subset rather than the source face</b>, for FS-06 §11.6's reason for
    /// reading the advances there: §11.2 copies a retained <c>glyf</c> record's contours verbatim
    /// and §11.1 always retains gid 0, so the two are the same bytes today, and the subset is the
    /// reading that stays true if either rule moves. It is also the only one this seam has.
    /// </para>
    /// </remarks>
    internal IReadOnlyList<IrPathSeg>? NotdefOutline(double sizePt) => Outlines().Outline(NotdefGid, sizePt);

    /// <summary>Whether showing a retained glyph puts ink on the page.</summary>
    /// <param name="gid">The glyph id.</param>
    /// <returns><see langword="false"/> for a space.</returns>
    /// <exception cref="InvalidOperationException">As <see cref="NotdefOutline"/>.</exception>
    internal bool HasInk(ushort gid) => Outlines().Outline(gid, UnitsPerEm) is { Count: > 0 };

    /// <summary>
    /// The glyph FS-07 §4 shows to nobody, or <see langword="null"/> when the font has none: one with ink
    /// and a width that reads as a space. FS-06 §11.1 keeps it in every subset that has to draw gid 0.
    /// </summary>
    /// <remarks>
    /// Never a glyph with another text. A reader that does not know <c>/ActualText</c> would copy it, and
    /// an amount would begin with a digit it does not have.
    /// </remarks>
    internal ushort? SilentGid
    {
        get
        {
            foreach ((ushort gid, string text) in _gidToUnicode)
            {
                if (text == " " && _widths[gid] > 0.0 && gid != NotdefGid && HasInk(gid))
                {
                    return gid;
                }
            }

            return null;
        }
    }

    private SfntGlyphOutlines Outlines()
    {
        if (_outlines is null && !SfntGlyphOutlines.TryRead(SubsetBytes, OutlineProvenance, out _outlines))
        {
            throw new InvalidOperationException(
                "The subset carries no glyph outlines, so gid 0 has no shape to draw. " + OutlineProvenance);
        }

        return _outlines;
    }

    /// <summary>Design units as whole thousandths of the em, which is what a font descriptor counts in.</summary>
    private int Thousandths(int units) =>
        (int)Math.Round(units * 1000.0 / UnitsPerEm, MidpointRounding.ToEven);

    /// <summary>The same for an edge of a box that has to hold everything: rounded away from its middle.</summary>
    private int Outward(int units, int direction) =>
        direction * (int)Math.Ceiling(direction * units * 1000.0 / UnitsPerEm);

    /// <summary>
    /// The CIDFont's <c>/W</c> array as PDF syntax: runs of consecutive gids as
    /// <c>c [w1 w2 …]</c>, in the retained set's own ascending order.
    /// </summary>
    /// <returns>The array, brackets included.</returns>
    internal string WidthsArray()
    {
        var array = new StringBuilder("[");

        int index = 0;
        while (index < UsedGids.Count)
        {
            int last = index;
            while (last + 1 < UsedGids.Count && UsedGids[last + 1] == UsedGids[last] + 1)
            {
                last++;
            }

            if (index > 0)
            {
                array.Append(' ');
            }

            array.Append(UsedGids[index].ToString(CultureInfo.InvariantCulture)).Append(" [");
            for (int gid = index; gid <= last; gid++)
            {
                if (gid > index)
                {
                    array.Append(' ');
                }

                array.Append(PdfOperands.Coordinate(_widths[UsedGids[gid]]));
            }

            array.Append(']');
            index = last + 1;
        }

        return array.Append(']').ToString();
    }

    /// <summary>
    /// FS-07 §7 row 6's <c>CIDSet</c>: one bit per CID, high-order bit first, set for every CID the
    /// subset program defines.
    /// </summary>
    /// <returns>The stream data — <see cref="GlyphCount"/> bits, rounded up to whole bytes.</returns>
    /// <remarks>
    /// <para>
    /// <b>Every defined glyph, not every drawn one, and that is ISO 19005-2 §6.2.11.4.2 rather than
    /// a choice.</b> The clause makes a <c>CIDSet</c> identify "all CIDs which are present in the
    /// font program, <em>regardless of whether a CID in the font is referenced or used by the PDF or
    /// not</em>"; FS-07 §4 writes <c>/CIDToGIDMap /Identity</c>, so a CID is a gid and the CIDs
    /// present are the program's glyph slots — <see cref="GlyphCount"/> of them. FS-06 §11.3 keeps
    /// the face's original ids and drops a glyph by emptying its <c>glyf</c> record rather than by
    /// removing the slot, so a subset that draws twenty glyphs still defines every one the face did.
    /// </para>
    /// <para>
    /// <b>Measured, on this repository's own emission (RE-690).</b> Written from the retained set —
    /// which is what FS-07 §7 row 6's implementation column said before this front wired the
    /// validator its acceptance column names — <c>spec/fixtures/PDF/min-text</c> listed 20 of the
    /// subset's 2 783 CIDs and veraPDF 1.30.2 failed the document on clause 6.2.11.4.2 test 2, the
    /// only failed rule in the whole PdfA2b fixture set. Written from the count, the same document
    /// validates clean. The value is not information — every bit is set — but the object is what the
    /// clause constrains, and an all-ones bit string deflates to a handful of bytes.
    /// </para>
    /// <para>
    /// <b>Bits above the count are zero, and the last byte is the only place they can occur.</b> ISO
    /// 32000-1 makes the stream a bit string rather than a byte count, so a program whose glyph
    /// count is not a multiple of eight leaves the low bits of the final byte unset — they name CIDs
    /// the program does not define, and setting them would claim glyphs that are not there.
    /// </para>
    /// </remarks>
    internal byte[] CidSet()
    {
        byte[] bits = new byte[(GlyphCount + 7) / 8];
        Array.Fill(bits, (byte)0xFF);

        int spare = (bits.Length * 8) - GlyphCount;
        if (spare > 0)
        {
            bits[^1] = (byte)(0xFF << spare);
        }

        return bits;
    }

    /// <summary>
    /// FS-07 §4's <c>ToUnicode</c> CMap: <c>bfchar</c> entries mapping each two-byte glyph code to
    /// its cluster string as UTF-16BE — several code units for a multi-character cluster, a
    /// surrogate pair for a character above U+FFFF — in the handoff's own order, in sections of at
    /// most <see cref="CMapEntriesPerSection"/>.
    /// </summary>
    /// <returns>The CMap program, ASCII, LF-terminated lines.</returns>
    internal string ToUnicodeCMap()
    {
        var cmap = new StringBuilder(CMapHeader);

        KeyValuePair<ushort, string>[] entries = [.. _gidToUnicode];
        for (int start = 0; start < entries.Length; start += CMapEntriesPerSection)
        {
            int count = Math.Min(CMapEntriesPerSection, entries.Length - start);
            cmap.Append(count.ToString(CultureInfo.InvariantCulture)).Append(" beginbfchar\n");
            for (int index = start; index < start + count; index++)
            {
                (ushort gid, string text) = entries[index];
                cmap.Append('<').Append(gid.ToString("X4", CultureInfo.InvariantCulture)).Append("> <");
                foreach (char unit in text)
                {
                    cmap.Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
                }

                cmap.Append(">\n");
            }

            cmap.Append("endbfchar\n");
        }

        return cmap.Append(CMapFooter).ToString();
    }

    /// <summary>
    /// A string as the characters of a PDF name token (ISO 32000-1 §7.3.5), without the leading
    /// slash: UTF-8, with every byte outside <c>0x21</c>–<c>0x7E</c>, every delimiter and
    /// <c>#</c> itself written as <c>#xx</c>.
    /// </summary>
    /// <param name="value">The name's value.</param>
    /// <returns>The token characters.</returns>
    internal static string NameToken(string value)
    {
        var token = new StringBuilder(value.Length);
        foreach (byte octet in Encoding.UTF8.GetBytes(value))
        {
            bool regular = octet is >= 0x21 and <= 0x7E && "()<>[]{}/%#".IndexOf((char)octet, StringComparison.Ordinal) < 0;
            if (regular)
            {
                token.Append((char)octet);
            }
            else
            {
                token.Append('#').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return token.ToString();
    }
}
