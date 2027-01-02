using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Text.Tests;

/// <summary>
/// One face of a fixture's <c>fonts/</c> directory: what it is called, what it says it is, and
/// what its <c>OS/2.fsType</c> permits.
/// </summary>
/// <param name="FileName">The file name inside the fixture's <c>fonts/</c> directory.</param>
/// <param name="Family">The family the face declares in <c>name</c> ID 1 and ID 16.</param>
/// <param name="Bold">Whether <c>OS/2.fsSelection</c> declares BOLD.</param>
/// <param name="Italic">Whether <c>OS/2.fsSelection</c> declares ITALIC.</param>
/// <param name="FsType">
/// <c>OS/2.fsType</c>. <c>0</c> is installable embedding; <c>2</c> is the restricted-embedding bit
/// FS-06 §1's gate rejects.
/// </param>
/// <param name="Covers">
/// The characters the face's <c>cmap</c> maps, in ascending code-point order, onto glyphs 1..n.
/// <see langword="null"/> — every face but the CJK one — takes
/// <see cref="TextFixtures.DefaultCoverage"/>, the ten digits.
/// </param>
/// <param name="OutlineUnits">
/// The side, in design units, of the square contour every glyph of the face draws — or <c>0</c>,
/// which is every face but <see cref="TextFixtures.SansOutlinedRegular"/> and writes the empty
/// <c>glyf</c> FS-06 §1 has never needed. Only FS-06 §14 does: an emboldening and a shear are both
/// operations on ink, so a face with nothing to draw renders its two fixtures identically whatever
/// the back-ends do.
/// </param>
/// <remarks>
/// <see cref="Covers"/> is a string rather than a list of code points so the record keeps value
/// equality: two faces that map the same characters are the same face, and a collection member
/// would compare by reference and make them two.
/// </remarks>
internal sealed record FixtureFace(
    string FileName,
    string Family,
    bool Bold,
    bool Italic,
    int FsType,
    string? Covers = null,
    int OutlineUnits = 0)
{
    /// <summary>
    /// The fonts of a collection (<c>.ttc</c>), first to last, or empty for a file that is one font. Then
    /// what the record says of itself beside its file name says nothing: a collection has no family.
    /// </summary>
    internal IReadOnlyList<FixtureFace> Members { get; init; } = [];
}

/// <summary>
/// One worksheet of a fixture's workbook: what it is called, and the styled runs whose cells it
/// carries.
/// </summary>
/// <remarks>
/// Every fixture but <see cref="TextFixtures.CjkDetect"/> has exactly one. That one has two,
/// because FS-06 §10's W5006 fires "once per sheet" and a cadence stated per sheet cannot be
/// falsified inside a single-sheet workbook.
/// </remarks>
/// <param name="Name">The sheet name, as <c>xl/workbook.xml</c> declares it.</param>
/// <param name="Runs">The sheet's styled runs, in row order.</param>
internal sealed record FixtureSheet(string Name, IReadOnlyList<FixtureRun> Runs);

/// <summary>
/// One styled run of a fixture's workbook: a <c>fonts/font</c> record in <c>xl/styles.xml</c>, the
/// <c>cellXfs/xf</c> that applies it, and — unless the run says otherwise — the one cell that
/// carries it.
/// </summary>
/// <remarks>
/// The <see cref="FontKey"/> FS-01 §6 will produce from that style record, written the other way
/// round — so a fixture declares which requests its workbook makes and the generator writes the
/// package that makes them.
/// </remarks>
/// <param name="Family">The family the <c>font/name</c> record names.</param>
/// <param name="Bold">Whether the record carries <c>&lt;b/&gt;</c>.</param>
/// <param name="Italic">Whether the record carries <c>&lt;i/&gt;</c>.</param>
/// <param name="Text">
/// The cell's literal text, for a fixture whose subject is the text itself —
/// <see cref="TextFixtures.ShapeKernLiga"/> and <see cref="TextFixtures.RtlDetectM1"/>.
/// <see langword="null"/> derives it from the family and style instead, which is what the four
/// FS-06 §1 and §3 fixtures do.
/// </param>
/// <param name="Cell">
/// Whether the run gets a cell. <see langword="false"/> contributes the <c>font</c> and <c>xf</c>
/// records and nothing in the sheet, for a style table that has to declare a face no cell selects.
/// </param>
/// <param name="RichRuns">
/// The rich-text runs the cell carries instead of a single string, for a fixture whose subject is
/// what several differently-styled runs of one cell do (FS-01 §5, §6.4; FS-02 rich text).
/// <see langword="null"/> writes <see cref="Text"/> as one <c>&lt;t&gt;</c> instead.
/// </param>
/// <param name="TextRotation">
/// What the run's <c>cellXfs/xf/alignment/@textRotation</c> states, for a fixture whose subject is a
/// rotation (FS-01 §5). <see langword="null"/> — every fixture but
/// <see cref="TextFixtures.VerticalRotation255"/> — writes no <c>alignment</c> element and no
/// <c>applyAlignment</c> at all, which is what keeps the other eight workbooks' committed bytes, and
/// therefore their <c>spec/excel-verdicts.json</c> hashes, exactly where they were.
/// </param>
/// <param name="SizePt">
/// The size the <c>font</c> record's <c>sz</c> states. 11 pt — Excel's default, and what every
/// fixture but <see cref="TextFixtures.UnderlineVariants"/>'s floor cell asks for.
/// </param>
/// <param name="Underline">
/// What the <c>font</c> record's <c>u</c> states (FS-01 §5). <see cref="UnderlineKind.None"/> writes
/// no <c>u</c> element at all.
/// </param>
/// <param name="Strike">Whether the <c>font</c> record carries <c>&lt;strike/&gt;</c>.</param>
/// <remarks>
/// <see cref="SizePt"/>, <see cref="Underline"/> and <see cref="Strike"/> are the <b>cell font's</b>,
/// which is where a workbook states a style that covers a whole cell — and, for the two accounting
/// underline kinds, the only place desktop Excel draws one from at all
/// (<c>spec/fixtures/TXT/underline-variants/README.md</c> §Excel records the observation). Their
/// defaults write exactly the bytes every earlier fixture committed, so adding them moved no
/// <c>sha256</c>.
/// </remarks>
internal sealed record FixtureRun(
    string Family,
    bool Bold = false,
    bool Italic = false,
    string? Text = null,
    bool Cell = true,
    IReadOnlyList<FixtureRichRun>? RichRuns = null,
    int? TextRotation = null,
    double SizePt = 11.0,
    UnderlineKind Underline = UnderlineKind.None,
    bool Strike = false);

/// <summary>
/// One rich-text run inside a fixture cell's inline string: an <c>&lt;r&gt;</c> with its own
/// <c>rPr</c> (FS-01 §5, §6.4).
/// </summary>
/// <remarks>
/// Every run states its own <c>sz</c>, so what size a run asks for never depends on the
/// <c>cellXfs</c> entry its cell selects — which matters for FS-06 §7, whose baseline shift is a
/// fraction of the size <b>this run</b> asked for and not of the cell's or the segment's.
/// </remarks>
/// <param name="Text">The run's characters.</param>
/// <param name="SizePt">
/// The size its <c>rPr/sz</c> states — the original size, before FS-06 §7's reduction.
/// </param>
/// <param name="VertAlign">
/// What its <c>rPr/vertAlign</c> says. <see cref="VertAlignKind.Baseline"/> writes no
/// <c>vertAlign</c> element at all, which is how a workbook spells a run on the baseline.
/// </param>
/// <param name="Underline">
/// What its <c>rPr/u</c> says (FS-01 §5, §6.4) — the decoration FS-06 §8 draws.
/// <see cref="UnderlineKind.None"/> writes no <c>u</c> element at all, which is how a workbook
/// spells an undecorated run; <c>u val="none"</c> is a different spelling FS-01's own fixtures pin.
/// </param>
/// <param name="Strike">
/// Whether its <c>rPr</c> carries <c>&lt;strike/&gt;</c>. FS-06 §8's strikethrough is the one
/// decoration that is a toggle rather than an enum, so the workbook spells it by the element's
/// presence.
/// </param>
internal sealed record FixtureRichRun(
    string Text,
    double SizePt,
    VertAlignKind VertAlign = VertAlignKind.Baseline,
    UnderlineKind Underline = UnderlineKind.None,
    bool Strike = false);

/// <summary>
/// The generator behind <c>spec/fixtures/TXT/*</c>: the workbooks, and the purpose-built faces
/// their <c>fonts/</c> directories carry.
/// </summary>
/// <remarks>
/// <para>
/// <b>The faces are written byte by byte, not vendored.</b> A real font would have to come from
/// somewhere, and the two things the fixtures that ship one are about — a family name nothing else
/// in the tree claims, and an <c>OS/2.fsType</c> that forbids embedding — are exactly the things one
/// would then have to edit into it. (The two FS-06 §3 fixtures ship no face at all: step 4 is what
/// answers when steps 1–3 have nothing.) Patching a bundled face is the one thing that is not on
/// the table: Carlito and Caladea ship under the SIL OFL with "Carlito" and "Caladea" as Reserved
/// Font Names, and a modified copy of either sitting beside the pristine vendored ones would make
/// <c>Assets/manifest.json</c>'s provenance a thing a reader has to check rather than read. Nothing
/// here is derived from them; every table is written from the format.
/// </para>
/// <para>
/// <b>Written here rather than in <c>Rendlio.Harness</c>.</b> The harness exists so a fixture's
/// bytes cannot follow the code under test, and <see cref="SyntheticSfnt"/> already satisfies that
/// on its own: it writes big-endian fields straight from the sfnt format and references nothing in
/// <c>src/Rendlio.Text</c>. A second sfnt writer in the harness would be the drift that rule exists
/// to prevent, one layer down. The workbook half does use the harness — <see cref="ZipBuilder"/>,
/// compiled in by source — because a second raw ZIP writer would be that same drift.
/// </para>
/// <para>
/// The committed bytes are what the tests read; this type exists so they can be rebuilt and
/// inspected rather than excavated. <see cref="TextFixtureRegeneration"/> is the opt-in that
/// rewrites them.
/// </para>
/// </remarks>
internal static class TextFixtures
{
    /// <summary>FS-06 §1 step 1 — a fonts-directory face beats the bundled set and the last resort.</summary>
    internal const string ResolveFontsDir = "TXT/resolve-fonts-dir";

    /// <summary>FS-06 §1's fsType gate — a restricted face is skipped and W5008 is emitted.</summary>
    internal const string ResolveFsTypeRestricted = "TXT/resolve-fstype-restricted";

    /// <summary>
    /// FS-06 §3's two <c>metric-substitute</c> rows — Calibri → Carlito and Cambria → Caladea.
    /// </summary>
    internal const string ResolveMetricSubst = "TXT/resolve-metric-subst";

    /// <summary>
    /// FS-06 §3's two <c>missing-default</c> rows — Aptos and Aptos Narrow → Carlito, the families
    /// with no metric-compatible open substitute at all.
    /// </summary>
    internal const string ResolveAptos = "TXT/resolve-aptos";

    /// <summary>
    /// FS-06 §3's three Liberation rows — Arial/Helvetica, Times New Roman and Courier New — in
    /// four styles apiece, which is what ADR-018 changed about them.
    /// </summary>
    internal const string ResolveLiberation = "TXT/resolve-liberation";

    /// <summary>
    /// FS-06 §3's Segoe UI and Georgia rows, and the one bundled family that ships no italic.
    /// </summary>
    internal const string ResolveSelawikGelasio = "TXT/resolve-selawik-gelasio";

    /// <summary>FS-06 §1 step 5b, all three classes, through families §3 has no row for.</summary>
    internal const string FamilyClassFallback = "TXT/family-class-fallback";

    /// <summary>
    /// FS-06 §6.5's feature set — a kerning pair and a standard ligature, in the bundled font.
    /// </summary>
    internal const string ShapeKernLiga = "TXT/shape-kern-liga";

    /// <summary>
    /// FS-06 §10's M1 detection — CJK with no covering font, and the same workbook with one.
    /// </summary>
    internal const string CjkDetect = "TXT/cjk-detect";

    /// <summary>
    /// FS-06 §6.4 and §10 with a font folder: letters Calibri does not have, in a workbook that names no
    /// other font, are drawn with the fonts of a collection in the folder, whatever their names.
    /// </summary>
    internal const string CjkFallback = "TXT/cjk-fallback";

    /// <summary>
    /// FS-06 §6.3's M1 bidi rule — right-to-left text detected, reported and drawn left to right.
    /// </summary>
    internal const string RtlDetectM1 = "TXT/rtl-detect-m1";

    /// <summary>
    /// FS-06 §11's subsetting contract — the subset bytes and the §11.5 tag, pinned by digest and
    /// identical on win-x64 and linux-x64.
    /// </summary>
    internal const string SubsetDeterminism = "TXT/subset-determinism";

    /// <summary>
    /// FS-06 §7's three factors — the <c>2/3</c> scale and the two baseline shifts — over rich-text
    /// runs in the x² / H₂O pattern, at one size and at two.
    /// </summary>
    internal const string VertAlignSuperSub = "TXT/vertalign-super-sub";

    /// <summary>
    /// FS-06 §9's vertical stacking — one cell at <c>textRotation="255"</c> whose text is a
    /// multi-code-point grapheme cluster followed by a pair that would ligate on a horizontal line.
    /// </summary>
    internal const string VerticalRotation255 = "TXT/vertical-255";
    /// <summary>
    /// FS-06 §8's geometry table — all four underline kinds, the strikethrough, the 0.5 pt
    /// thickness floor, the §7 interaction and OPEN-6's trailing space — as <c>fillRect</c> ops
    /// after the <c>text</c> ops they decorate.
    /// </summary>
    internal const string UnderlineVariants = "TXT/underline-variants";

    /// <summary>
    /// FS-06 §12's line-break opportunities — seven cells whose break units are the ones FS-03
    /// §8.5's greedy fill will actually meet in a spreadsheet, beside Unicode's own conformance
    /// data for the algorithm as a whole.
    /// </summary>
    internal const string LineBreakUax14 = "TXT/linebreak-uax14";

    /// <summary>
    /// FS-06 §14.1 — bold asked of a family that has only a regular face, so the back-ends
    /// embolden its outlines.
    /// </summary>
    internal const string SyntheticBold = "TXT/synthetic-bold";

    /// <summary>
    /// FS-06 §14.2 — italic asked of the same family, so the back-ends shear its outlines; and
    /// bold italic, which asks for both at once.
    /// </summary>
    internal const string SyntheticOblique = "TXT/synthetic-oblique";

    /// <summary>
    /// The text both §14 fixtures' cells carry. Digits, because <see cref="DefaultCoverage"/> is
    /// what a face built by this generator maps and a cell of letters would be ten
    /// <c>.notdef</c>s — a fixture about ink cannot be spelled in a glyph the face does not have.
    /// The second size is a second cell rather than a second workbook, so that
    /// <c>strokeWidthPt = sizePt / 32</c> is falsifiable against a constant width from one file.
    /// </summary>
    internal const string SyntheticStyleText = "0123456789";

    /// <summary>The second size both §14 fixtures ask their synthesised style at.</summary>
    /// <remarks>
    /// 24 pt beside the default 11: FS-06 §14.1's stroke is <c>sizePt / 32</c>, so the two cells
    /// want 0.34375 pt and 0.75 pt of pen. An implementation that fixed the width at one value, or
    /// took it off a size other than the run's, gives one number for both cells.
    /// </remarks>
    internal const double SyntheticStyleSecondSizePt = 24.0;

    /// <summary>The subdirectory a fixture that ships faces puts them in.</summary>
    internal const string FontsDirectory = "fonts";

    /// <summary>The one sheet every fixture but <see cref="CjkDetect"/> carries.</summary>
    internal const string FontsSheet = "Fonts";

    /// <summary>
    /// <see cref="CjkDetect"/>'s first sheet: two CJK cells and the ASCII control, so ONE W5006
    /// stands for two cells.
    /// </summary>
    internal const string CjkSheet = "Cjk";

    /// <summary>
    /// <see cref="CjkDetect"/>'s second sheet: one CJK cell, whose W5006 is the second — which is
    /// what makes "once per sheet" per SHEET rather than per conversion.
    /// </summary>
    internal const string CjkSecondSheet = "Cjk2";

    /// <summary>
    /// The family <see cref="ResolveFontsDir"/> ships and its workbook asks for. Two words and a
    /// space, so the matcher's trim and its case-fold both have something to do, and a name no
    /// vendor ships so a host's own font set can never satisfy the request by accident.
    /// </summary>
    internal const string SansFamily = "Rendlio Fixture Sans";

    /// <summary>The family <see cref="ResolveFsTypeRestricted"/> ships, whose face forbids embedding.</summary>
    internal const string RestrictedFamily = "Rendlio Fixture Restricted";

    /// <summary>
    /// The family <see cref="CjkDetect"/> ships and its workbook asks for — in every cell,
    /// including the ASCII control.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The workbook asks for the fixture's own family on purpose.</b> FS-06 §10's guidance path
    /// is §1 <em>step 1</em> — "place Noto Sans CJK … in <c>--fonts-dir</c>; Rendlio then resolves
    /// it via §1 step 1 and renders normally" — and step 1 is a family-name match. So the only
    /// coherent way for one workbook to have both a detected and a rendered variant is for it to
    /// name the face the directory supplies. Routing a request for some other family through to a
    /// user font would be FS-06 §6.4's fallback chain reaching into step 1, which the FS does not
    /// say and which is <c>F-TXT-fallback-config</c>'s M5 subject.
    /// </para>
    /// <para>
    /// A name no vendor ships, like its two siblings, so a host's own font set can never satisfy
    /// the request by accident — which is what makes the no-directory variant a genuine "no
    /// covering font" rather than a machine that happens to lack one.
    /// </para>
    /// </remarks>
    internal const string CjkFamily = "Rendlio Fixture CJK";

    /// <summary>FS-06 §3's first row: substituted by metric-compatible Carlito.</summary>
    internal const string CalibriFamily = "Calibri";

    /// <summary>FS-06 §3's second row: substituted by metric-compatible Caladea.</summary>
    internal const string CambriaFamily = "Cambria";

    /// <summary>FS-06 §3's third row: no metric-compatible substitute exists (W5001).</summary>
    internal const string AptosFamily = "Aptos";

    /// <summary>FS-06 §3's fourth row, and the one whose spelling carries a space.</summary>
    internal const string AptosNarrowFamily = "Aptos Narrow";

    /// <summary>FS-06 §3's first Liberation row, whose substitute is Liberation Sans.</summary>
    internal const string ArialFamily = "Arial";

    /// <summary>The second spelling of that same row — one decision, two names.</summary>
    internal const string HelveticaFamily = "Helvetica";

    /// <summary>FS-06 §3's Times New Roman row, whose substitute is Liberation Serif.</summary>
    internal const string TimesNewRomanFamily = "Times New Roman";

    /// <summary>FS-06 §3's Courier New row, whose substitute is Liberation Mono.</summary>
    internal const string CourierNewFamily = "Courier New";

    /// <summary>FS-06 §3's Segoe UI row, whose substitute ships no italic.</summary>
    internal const string SegoeUiFamily = "Segoe UI";

    /// <summary>FS-06 §3's Georgia row, whose substitute is Gelasio.</summary>
    internal const string GeorgiaFamily = "Georgia";

    /// <summary>
    /// FS-06 §2's Selawik — the one bundled family that ships fewer than four faces: an upright
    /// weight pair and no italic (ADR-018). Requested directly, it is how §1's style-preference
    /// order is reached through the honoured-family path with the bundled set alone.
    /// </summary>
    internal const string SelawikFamily = "Selawik";

    /// <summary>A family FS-06 §1 step 5b's name table calls a serif.</summary>
    internal const string GaramondFamily = "Garamond";

    /// <summary>A family that table calls monospaced.</summary>
    internal const string ConsolasFamily = "Consolas";

    /// <summary>
    /// A family it deliberately does not carry: Twentieth Century is a geometric sans, so it takes
    /// step 5b's default rather than the serif its name suggests.
    /// </summary>
    internal const string TwCenMtFamily = "Tw Cen MT";

    /// <summary>
    /// The family <see cref="ShapeKernLiga"/>'s workbook asks for: bundled Carlito (FS-06 §2), so
    /// the shaping fixture resolves through §1 step 3 in silence and every warning its assertions
    /// see belongs to §6.
    /// </summary>
    internal const string ShapedFamily = "Carlito";

    /// <summary>
    /// The text <see cref="ShapeKernLiga"/>'s cell carries: a pair Carlito would kern, a space, and two letters
    /// it would join. In a cell it does neither (FS-06 §6.5).
    /// </summary>
    /// <remarks>
    /// Both are in Carlito's own tables and were read out of them rather than out of a
    /// shaped result — <c>GPOS</c> <c>kern</c> gives A+V an XAdvance of −89 design units and
    /// <c>GSUB</c> <c>liga</c> maps f+i to one glyph. The fixture's <c>README.md</c> records where
    /// each number comes from.
    /// </remarks>
    internal const string ShapedText = "AV fi";

    /// <summary>
    /// <see cref="CjkDetect"/>'s first CJK cell: Han then Hiragana — U+4E2D U+6587 U+3072 U+3089.
    /// </summary>
    /// <remarks>
    /// Two of FS-06 §10's five scripts in one cell, which §6.2 cuts into two script runs. One cell
    /// with two uncovered runs is still one <c>F-TXT-cjk</c> occurrence and contributes one W5006
    /// to its sheet, so this is what makes both cadences say something the other does not.
    /// </remarks>
    internal const string CjkHanHiraganaText = "中文ひら";

    /// <summary>
    /// <see cref="CjkDetect"/>'s second CJK cell: Katakana then Hangul — U+30AB U+30BF U+D55C
    /// U+AE00. A second cell on the same sheet, which is the other half of "once per sheet".
    /// </summary>
    internal const string CjkKatakanaHangulText = "カタ한글";

    /// <summary>
    /// <see cref="CjkDetect"/>'s third CJK cell, alone on the second sheet: Bopomofo — U+3105
    /// U+3106. The fifth of §10's scripts, and the sheet whose W5006 is the second one.
    /// </summary>
    internal const string CjkBopomofoText = "ㄅㄆ";

    /// <summary>
    /// <see cref="CjkDetect"/>'s control cell: Latin, in the same requested family as the CJK ones.
    /// </summary>
    /// <remarks>
    /// The same family deliberately. A control cell that asked for a different family would prove
    /// only that a different request behaves differently; asking for the same one proves FS-06
    /// §10's detection keys on the SCRIPT of the run. Its glyphs come from the bundled Carlito
    /// either way — by §1 step 5b's sans class when there is no directory, by a §6.4 hop out of the
    /// CJK face when there is — and it reports no <c>F-TXT-cjk</c> entry and no W5006 in either
    /// variant.
    /// </remarks>
    internal const string AsciiControlText = "ASCII";

    /// <summary>
    /// The characters <see cref="CjkRegular"/>'s <c>cmap</c> maps, ascending — the union of the
    /// three CJK cells' text, and nothing else.
    /// </summary>
    /// <remarks>
    /// Ten characters and no more, which is the whole point: FS-06 §10 says no CJK font is bundled
    /// because Noto Sans CJK is ~35 MB per weight, and this fixture's face has to be a font a unit
    /// fixture can carry (docs/DEVELOPMENT.md §6: inputs under 200 KB). Covering only what the
    /// workbook says is also what makes the ASCII control cell hop out of this face in the rendered
    /// variant, which the assertions read.
    /// </remarks>
    internal const string CjkCoverage = "ひらカタㄅㄆ中文글한";

    /// <summary>
    /// The characters a face maps when <see cref="FixtureFace.Covers"/> is <see langword="null"/>:
    /// the ten digits, which is what FS-06 §4's MDW measurement reads.
    /// </summary>
    internal const string DefaultCoverage = "0123456789";

    /// <summary>
    /// <see cref="RtlDetectM1"/>'s first cell: four Hebrew letters, Bidi_Class <c>R</c> throughout.
    /// </summary>
    /// <remarks>
    /// <para>
    /// U+05E9 U+05DC U+05D5 U+05DD — <c>shalom</c>. Written as escapes rather than as literal
    /// characters, and every right-to-left string in this file is: an editor lays a literal one out
    /// in <em>visual</em> order, so the source would show the characters in an order that is not the
    /// order the file stores or the fixture asserts. The whole subject of this fixture is the
    /// difference between those two orders, and source a reader has to un-reverse in their head is
    /// the wrong place to start.
    /// </para>
    /// <para>
    /// No bundled face covers Hebrew (FS-06 §2 ships Carlito and Caladea, whose <c>cmap</c>s carry
    /// no U+05xx at all), so these characters also reach FS-06 §6.7 as missing glyphs. That is the
    /// honest current state and the fixture asserts it too — the point of §6.3 is that the
    /// right-to-left <em>reading</em> is reported whether or not the glyphs were there to draw.
    /// </para>
    /// </remarks>
    internal const string HebrewText = "\u05E9\u05DC\u05D5\u05DD";

    /// <summary>
    /// <see cref="RtlDetectM1"/>'s second cell: four Arabic letters, Bidi_Class <c>AL</c>
    /// throughout — U+0633 U+0644 U+0627 U+0645, <c>salam</c>.
    /// </summary>
    /// <remarks>
    /// A cell of its own rather than only inside <see cref="MixedText"/>, because R and AL are two
    /// property values and §6.3's rule is stated over both: a table that had lost the AL half would
    /// still pass every assertion a Hebrew-only fixture could make.
    /// </remarks>
    internal const string ArabicText = "\u0633\u0644\u0627\u0645";

    /// <summary>
    /// <see cref="RtlDetectM1"/>'s third cell: Latin, Hebrew, Latin, Arabic, Latin — one cell with
    /// <b>two</b> right-to-left runs in it.
    /// </summary>
    /// <remarks>
    /// The dedup case, from the side that can fail silently: §6.3's cadence is one W5005 per cell,
    /// so this cell must produce exactly one however many runs it holds. It is also the mixed case,
    /// and the one where "logical order" is visible in the report — the ops come back in the order
    /// the characters are stored, not in the order UAX#9 would paint them.
    /// </remarks>
    internal const string MixedText = "A " + HebrewText + " B " + ArabicText + " C";

    /// <summary>
    /// <see cref="RtlDetectM1"/>'s fourth cell: Latin only, and the fixture's control.
    /// </summary>
    /// <remarks>
    /// The silence half of the rule. Without it the fixture could not tell a detector that answers
    /// "yes" for every cell from one that reads the table, and a W5005 on an English sheet is the
    /// failure a user notices first.
    /// </remarks>
    internal const string ControlText = "Control";

    /// <summary>
    /// The text <see cref="SubsetDeterminism"/>'s cell carries: a standard ligature, a space and a
    /// precomposed accented letter.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every character is chosen for something FS-06 §11 has to get right, and all three were read
    /// out of Carlito's own tables rather than out of a shaped result — the fixture's
    /// <c>README.md</c> records where each came from.
    /// </para>
    /// <list type="bullet">
    /// <item>
    /// U+FB01, the <c>fi</c> of the presentation forms. Its glyph, 67, is <b>composite</b> over glyphs 2781, 75
    /// and 193 — none of which any shaped run names — so §11.3's closure is exercised by the golden path and a
    /// subset that emptied those components would paint nothing where the cell has letters. No two typed
    /// letters reach that glyph (§6.5).
    /// </item>
    /// <item>
    /// The space is glyph 2, whose <c>glyf</c> entry is empty in the source font: the one case where
    /// a retained glyph and an emptied one look the same in the rebuilt table, and correctly so.
    /// </item>
    /// <item>
    /// <c>e</c> + U+0301 is one cluster of two characters, so §11.6's "the whole cluster string to its lead
    /// glyph" has something to do. Its glyph is 2007, a second composite, whose own code point is U+00E9 — so
    /// §11.4's rebuilt <c>cmap</c> has three non-adjacent code points to segment rather than one run.
    /// </item>
    /// </list>
    /// </remarks>
    internal const string SubsetText = "\uFB01 e\u0301";

    /// <summary>
    /// The size every run of <see cref="VertAlignSuperSub"/>'s first two cells asks for — the
    /// "known size" FS-06 §7's fixture is built at, and the one the style table's own <c>sz</c>
    /// states.
    /// </summary>
    /// <remarks>
    /// 11 pt because it is Excel's default and because the three factors land on numbers a reader
    /// can check by hand: <c>2/3 × 11 = 7.3333…</c>, <c>0.5 × 11 = 5.5</c>, <c>0.2 × 11 = 2.2</c>.
    /// </remarks>
    internal const double VertAlignSizePt = 11.0;

    /// <summary>
    /// The second size <see cref="VertAlignSuperSub"/>'s third cell asks for, beside runs at
    /// <see cref="VertAlignSizePt"/>.
    /// </summary>
    /// <remarks>
    /// A super/subscript run at this size next to a baseline run at <see cref="VertAlignSizePt"/> is
    /// what makes "shifts computed from the <b>original</b> run size" (FS-06 §7) falsifiable against
    /// a shaper that took the size off the wrong run: <c>0.5 × 24 = 12</c> and
    /// <c>0.5 × 11 = 5.5</c> are not each other, and 24 is chosen so the reduced size
    /// <c>2/3 × 24</c> is exactly 16 pt and can be read off the golden without arithmetic.
    /// </remarks>
    internal const double VertAlignSecondSizePt = 24.0;

    /// <summary>
    /// The <c>alignment/@textRotation</c> FS-06 §9 is about: Excel's encoding for upright glyphs
    /// stacked top to bottom, and the one value in <c>ST_TextRotation</c>'s 0–255 range that is not
    /// an angle.
    /// </summary>
    internal const int VerticalTextRotation = 255;

    /// <summary>
    /// <see cref="VerticalRotation255"/>'s one cell: <c>e</c> + U+0301 COMBINING ACUTE ACCENT,
    /// then <c>f</c>, then <c>i</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Three characters and three grapheme clusters are the two things FS-06 §9's fixture row has to
    /// separate, and this text makes them disagree in both directions at once:
    /// </para>
    /// <list type="bullet">
    /// <item>
    /// <b>Two code points, one cluster.</b> <c>e</c> + U+0301 is a single extended grapheme cluster
    /// under UAX&#160;#29, and Carlito composes it into one glyph (2007, the same
    /// <see cref="CarlitoTables.SmallEAcute"/> FS-06 §6.4's own explanation turns on). A segmentation
    /// that walked code points would stack a bare <c>e</c> above a floating accent — two baselines
    /// where §9 states one.
    /// </item>
    /// <item>
    /// <b>Two clusters the font has one glyph for.</b> <c>f</c> and <c>i</c> are separate clusters, and
    /// Carlito's <c>liga</c> would make them <see cref="CarlitoTables.FiLigature"/>. §9 says each cluster is
    /// shaped in isolation, so here they are two whatever §6.5 switches on for a line.
    /// </item>
    /// </list>
    /// <para>
    /// Written as escapes rather than as literal composed characters: FS-06 §6.1 normalises
    /// nothing, so whether this text is U+0065 U+0301 or the single U+00E9 has to be a property of
    /// the declaration and not of whatever normalisation form the source file happened to be saved in.
    /// </para>
    /// </remarks>
    internal const string VerticalStackText = "\u0065\u0301\u0066\u0069";

    /// <summary>
    /// <see cref="LineBreakUax14"/>'s seven cells, in row order — one line-breaking question each.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every one is a shape a spreadsheet actually holds, because FS-03 §8.5's greedy fill is what
    /// consumes these units and a column of prose is not what it usually meets. In order: ordinary
    /// words, so that <c>SP ÷</c> is exercised at all; a currency amount, which UAX&#160;#14 §8.2
    /// Example 7 keeps whole and the annex's default LB25 would let a line break inside; an ISO
    /// date, whose hyphens are held by the same tailoring; <c>person(s)</c>, LB30's own example,
    /// where the parenthesis must not start a line; a hyphenated compound, which is the one place
    /// in the seven that <em>does</em> break at a hyphen (LB21); a no-break space, which is the
    /// difference between <c>GL</c> and <c>SP</c> and therefore between one unit and two; and two
    /// Han ideographs, which break between every pair because <c>ID</c> falls through to LB31.
    /// </para>
    /// <para>
    /// The no-break space is written as an escape rather than as itself, for the reason
    /// <see cref="VerticalStackText"/> is written as escapes: U+00A0 is an ordinary space to every
    /// editor and a different class to this front, so which one the fixture means has to be a
    /// property of the declaration and not of what a font drew in someone's terminal.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<string> LineBreakCells { get; } =
    [
        "Rendlio Sheets renders",
        "$1,234.56",
        "2026-09-05",
        "person(s) welcome",
        "state-of-the-art",
        "no\u00A0break",
        "中文",
    ];

    /// <summary>
    /// <see cref="VerticalRotation255"/>'s <c>stackTop</c> — FS-06 §9's, and a <b>caller input</b>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §9 names <c>stackTop</c> and the stack axis and derives neither, because both come out of the
    /// cell rect, the text insets and the alignment — all FS-03's, and FS-03 is not merged. So the
    /// fixture supplies them, the way it supplies the size, and the ordering between the two fronts
    /// is recorded in the fixture's <c>README.md</c>: when FS-03 reaches rotation it computes these
    /// two numbers and this fixture's golden becomes a fragment of an end-to-end one.
    /// </para>
    /// <para>
    /// The value is arbitrary, and deliberately not round: a golden whose first baseline had lost the
    /// <c>stackTop</c> term entirely would still look plausible against a 0, and 7.5 pt is exact in
    /// binary64 so nothing in the arithmetic below rounds.
    /// </para>
    /// </remarks>
    internal const double VerticalStackTopPt = 7.5;

    /// <summary>
    /// <see cref="VerticalRotation255"/>'s stack axis — the vertical line each cluster is centred
    /// on. A caller input, for the reason <see cref="VerticalStackTopPt"/> is.
    /// </summary>
    /// <remarks>
    /// 21.25 pt: exact in binary64, different from <see cref="VerticalStackTopPt"/> so a golden that
    /// swapped the two coordinates could not pass, and wide enough that every cluster's centred x
    /// stays positive — the three advances at 11 pt are 5.47…, 3.35… and 2.52… pt.
    /// </remarks>
    internal const double VerticalAxisXPt = 21.25;
    /// <summary>
    /// The size every cell of <see cref="UnderlineVariants"/> but one asks for — Excel's default,
    /// and a size at which none of FS-06 §8's rules is floored.
    /// </summary>
    /// <remarks>
    /// Carlito's <c>post.underlineThickness</c> is 194 over an em of 2048, so <c>t</c> comes out at
    /// 1.0419921875 pt here — comfortably above §8's 0.5 pt minimum, which is what makes the floor
    /// case a claim about the floor rather than about every cell in the fixture.
    /// </remarks>
    internal const double UnderlineSizePt = 11.0;

    /// <summary>
    /// The size <see cref="UnderlineVariants"/>'s floor cell asks for: small enough that FS-06 §8's
    /// <c>t = max(UnderlineThickness × sizePt, 0.5pt)</c> takes the minimum.
    /// </summary>
    /// <remarks>
    /// The floor engages below <c>0.5 × 2048 / 194</c> = 5.278… pt, so 5 pt is inside it and is a
    /// size Excel's own font-size box offers. At 5 pt the underline would be 0.4736328125 pt and is
    /// floored to 0.5, while the strikethrough — which §8 states with no floor beside it — stays at
    /// 0.3271484375 pt. One cell therefore pins both halves of that asymmetry.
    /// </remarks>
    internal const double UnderlineFlooredSizePt = 5.0;

    /// <summary>
    /// The left edge of the accounting span <see cref="UnderlineVariants"/>'s assertions supply, in
    /// the segment's own coordinates (FS-06 §8, <c>CellUnderline</c>).
    /// </summary>
    /// <remarks>
    /// Negative, and readably so: FS-03 §8.1's horizontal text inset is 1.5 pt, so a content box
    /// that begins 1.5 pt to the left of a left-aligned segment's origin is what a real caller would
    /// pass. It is also unmistakably not a number this front could have derived — no run of the
    /// fixture starts left of its own segment — which is the point: FS-06 §8's accounting span is
    /// FS-03's to compute, and a golden built from a span the shaper could have invented would not
    /// show that.
    /// </remarks>
    internal const double AccountingSpanXPt = -1.5;

    /// <summary>
    /// The width of that accounting span, in points: two inches, wider than any run the fixture
    /// shapes.
    /// </summary>
    /// <remarks>
    /// Wider than every run on purpose. FS-06 §8 spans the two accounting kinds over the cell
    /// content width and the other three decorations over <c>wRun</c>, so a span that happened to
    /// match a run's advance would let an implementation confuse the two and still produce this
    /// golden.
    /// </remarks>
    internal const double AccountingSpanWidthPt = 144.0;

    /// <summary>
    /// How far below the baseline Excel prints the accounting underline of Calibri at 11 pt: 25 pixels of a printer of 600 dpi
    /// (measured 2027-01-01, Excel 16.0.20625).
    /// </summary>
    internal const double AccountingTopPt = 3.0;

    /// <summary>How high that line is, and each of two: 6 pixels.</summary>
    internal const double AccountingHeightPt = 0.72;

    /// <summary>How far below the first of two the second begins: 12 pixels.</summary>
    internal const double AccountingStepPt = 1.44;

    /// <summary><c>OS/2.fsType</c> for installable embedding: no licence bit set at all.</summary>
    internal const int FsTypeInstallable = 0x0000;

    /// <summary>
    /// <c>OS/2.fsType</c> for restricted licence embedding — bit 1, and no editable bit beside it.
    /// The value FS-06 §1's gate names.
    /// </summary>
    internal const int FsTypeRestricted = 0x0002;

    /// <summary>The em square every fixture face declares.</summary>
    internal const ushort UnitsPerEm = 1000;

    /// <summary>How many glyphs every fixture face declares: <c>.notdef</c> and the ten digits.</summary>
    internal const ushort GlyphCount = 11;

    /// <summary>The advance every glyph of every fixture face carries, in design units.</summary>
    internal const ushort Advance = 500;

    /// <summary><c>OS/2.fsSelection</c> bit 0 — ITALIC.</summary>
    private const int FsSelectionItalic = 0x0001;

    /// <summary><c>OS/2.fsSelection</c> bit 5 — BOLD.</summary>
    private const int FsSelectionBold = 0x0020;

    /// <summary><c>OS/2.fsSelection</c> bit 6 — REGULAR.</summary>
    private const int FsSelectionRegular = 0x0040;

    /// <summary><c>head.macStyle</c> bit 0 — Bold.</summary>
    private const int MacStyleBold = 0x0001;

    /// <summary><c>head.macStyle</c> bit 1 — Italic.</summary>
    private const int MacStyleItalic = 0x0002;

    /// <summary>Windows platform id, encoding 1 (BMP), language 0x0409 (en-US).</summary>
    private const int WindowsPlatform = 3;

    private const int WindowsBmpEncoding = 1;

    private const int EnglishUnitedStates = 0x0409;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";

    /// <summary>
    /// How many entries each of <c>a:fmtScheme</c>'s four style lists carries.
    /// </summary>
    /// <remarks>
    /// <c>CT_StyleMatrix</c> (ECMA-376 Part 1 §20.1.4.1.14) gives each a <c>minOccurs</c> of three
    /// and desktop Excel enforces it — measured one omission at a time and recorded in
    /// <c>spec/fixtures/README.md</c> §3, where a theme part short of it is one of the two shared
    /// causes behind five refused fixtures. Same number, and the same reason, as
    /// <c>StyleFixtures.StyleMatrixMinimum</c>.
    /// </remarks>
    private const int StyleMatrixMinimum = 3;

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
    [
        CjkDetect,
        CjkFallback,
        FamilyClassFallback,
        LineBreakUax14,
        ResolveAptos,
        ResolveLiberation,
        ResolveSelawikGelasio,
        ResolveFontsDir,
        ResolveFsTypeRestricted,
        ResolveMetricSubst,
        RtlDetectM1,
        ShapeKernLiga,
        SubsetDeterminism,
        SyntheticBold,
        SyntheticOblique,
        UnderlineVariants,
        VertAlignSuperSub,
        VerticalRotation255,
    ];

    /// <summary>
    /// <see cref="VertAlignSuperSub"/>'s first cell: <c>x</c> on the baseline and a superscript
    /// <c>2</c> after it, both at <see cref="VertAlignSizePt"/> — the x² of FS-06 §7's fixture row.
    /// </summary>
    internal static IReadOnlyList<FixtureRichRun> SuperscriptCell { get; } =
    [
        new("x", VertAlignSizePt),
        new("2", VertAlignSizePt, VertAlignKind.Superscript),
    ];

    /// <summary>
    /// <see cref="VertAlignSuperSub"/>'s second cell: H₂O — a subscript between two baseline runs, so
    /// the shift is measured against a baseline that is stated on both sides of it and the pen is
    /// shown to carry on at the reduced width.
    /// </summary>
    internal static IReadOnlyList<FixtureRichRun> SubscriptCell { get; } =
    [
        new("H", VertAlignSizePt),
        new("2", VertAlignSizePt, VertAlignKind.Subscript),
        new("O", VertAlignSizePt),
    ];

    /// <summary>
    /// <see cref="VertAlignSuperSub"/>'s third cell: the mixed-size pair — both directions at
    /// <see cref="VertAlignSecondSizePt"/>, each next to a baseline run at
    /// <see cref="VertAlignSizePt"/>.
    /// </summary>
    /// <remarks>
    /// One segment carrying two sizes is the point. FS-06 §7's shifts are fractions of the size the
    /// shifted run itself asked for, and a segment where every run agreed about size could not tell
    /// that apart from a shift taken off the first run's size, the cell's, or the segment's.
    /// </remarks>
    internal static IReadOnlyList<FixtureRichRun> MixedSizeCell { get; } =
    [
        new("x", VertAlignSizePt),
        new("2", VertAlignSecondSizePt, VertAlignKind.Superscript),
        new("H", VertAlignSizePt),
        new("2", VertAlignSecondSizePt, VertAlignKind.Subscript),
    ];

    /// <summary>
    /// <see cref="VertAlignSuperSub"/>'s three cells, in sheet order — one declaration read by both
    /// the workbook generator and the assertions, so the bytes and the golden cannot describe
    /// different runs.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<FixtureRichRun>> VertAlignCells { get; } =
        [SuperscriptCell, SubscriptCell, MixedSizeCell];

    /// <summary>
    /// <see cref="UnderlineVariants"/>'s eight cells, in sheet order — one declaration read by both
    /// the workbook generator and the assertions, so the bytes and the golden cannot describe
    /// different runs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each cell's text is the <c>ST_UnderlineValues</c> token it asks for, the way the FS-06 §1 and
    /// §3 fixtures spell their cells with the style they request: a human who opens the workbook can
    /// read what each row is meant to show, and the four rules are then visibly different from one
    /// another rather than four copies of one line.
    /// </para>
    /// <list type="table">
    /// <listheader><term>cell</term><description>what it pins</description></listheader>
    /// <item><term><c>A1</c></term><description><c>single</c>: one rule at <c>yB + pos</c>, height <c>t</c>, spanning <c>wRun</c></description></item>
    /// <item><term><c>A2</c></term><description><c>double</c>: the second rule at <c>+2t</c>, which leaves a gap of exactly one <c>t</c></description></item>
    /// <item><term><c>A3</c></term><description><c>singleAccounting</c>: the line of the cell, where the caller says, not the run's</description></item>
    /// <item><term><c>A4</c></term><description><c>doubleAccounting</c>: two of them</description></item>
    /// <item><term><c>A5</c></term><description>strikethrough alone: above the baseline, at the font's own <c>OS/2</c> position and size</description></item>
    /// <item><term><c>A6</c></term><description>the 0.5 pt floor, at <see cref="UnderlineFlooredSizePt"/> — engaged for the underline and, in the same cell, not for the strike</description></item>
    /// <item><term><c>A7</c></term><description>FS-06 §7's seam: a struck and underlined superscript, whose rules are measured at the reduced size off the shifted baseline</description></item>
    /// <item><term><c>A8</c></term><description>OPEN-6's trailing space, which <c>wRun</c> includes — so the rule runs past the last visible glyph</description></item>
    /// </list>
    /// </remarks>
    internal static IReadOnlyList<IReadOnlyList<FixtureRichRun>> UnderlineCells { get; } =
    [
        [new("single", UnderlineSizePt, Underline: UnderlineKind.Single)],
        [new("double", UnderlineSizePt, Underline: UnderlineKind.Double)],
        [new("singleAccounting", UnderlineSizePt, Underline: UnderlineKind.SingleAccounting)],
        [new("doubleAccounting", UnderlineSizePt, Underline: UnderlineKind.DoubleAccounting)],
        [new("strike", UnderlineSizePt, Strike: true)],
        [new("tiny", UnderlineFlooredSizePt, Underline: UnderlineKind.Single, Strike: true)],
        [
            new("x", UnderlineSizePt),
            new(
                "2",
                UnderlineSizePt,
                VertAlignKind.Superscript,
                Underline: UnderlineKind.Single,
                Strike: true),
        ],
        [new("trail ", UnderlineSizePt, Underline: UnderlineKind.Single)],
    ];

    /// <summary>
    /// <see cref="ResolveFontsDir"/>'s one face: <see cref="SansFamily"/> Regular, installable.
    /// </summary>
    /// <remarks>
    /// Regular alone, deliberately. The workbook asks for the family in both Regular and Bold, so
    /// the one directory exercises both halves of FS-06 §1's style rule: an exact match that warns
    /// about nothing, and a family match with no Bold face, which takes the Regular →&#160;Bold
    /// →&#160;Italic →&#160;BoldItalic preference order and raises W5009.
    /// </remarks>
    internal static FixtureFace SansRegular { get; } =
        new("RendlioFixtureSans-Regular.ttf", SansFamily, Bold: false, Italic: false, FsTypeInstallable);

    /// <summary>
    /// The same Regular-only family with glyphs that actually draw — the face the two FS-06 §14
    /// fixtures ship.
    /// </summary>
    /// <remarks>
    /// A separate record rather than an outline switched on in <see cref="SansRegular"/>, because
    /// that face is <c>TXT/resolve-fonts-dir</c>'s and its committed bytes are pinned to a
    /// documented construction; §14 needs ink and §1 does not, so the two fixtures are served by
    /// two files. The family name is the same, which is what matters: both ask
    /// <see cref="SansFamily"/> for a face it does not ship.
    /// </remarks>
    internal static FixtureFace SansOutlinedRegular { get; } =
        new(
            "RendlioFixtureSans-Outlined-Regular.ttf",
            SansFamily,
            Bold: false,
            Italic: false,
            FsTypeInstallable,
            Covers: null,
            OutlineUnits: SyntheticStyleOutlineUnits);

    /// <summary>
    /// The side of the square every glyph of <see cref="SansOutlinedRegular"/> draws, in design
    /// units of a 1000-unit em: 350, against an advance of <see cref="Advance"/>.
    /// </summary>
    /// <remarks>
    /// Chosen so that neither synthesis closes the gap between neighbouring glyphs, which is what
    /// keeps a rendered page of this fixture readable as evidence. The gap is <c>500 − 350 = 150</c>
    /// units; FS-06 §14.1's emboldening spends <c>1000/32 = 31.25</c> of it (half on each glyph's
    /// facing edge) and §14.2's shear leans the top of a 350-unit square
    /// <c>350 × 0.2126 ≈ 74</c> units, so the worst case — the Bold Italic cell, which is both —
    /// still leaves about 45 units clear.
    /// </remarks>
    internal const int SyntheticStyleOutlineUnits = 350;

    /// <summary><see cref="ResolveFsTypeRestricted"/>'s one face: restricted embedding.</summary>
    internal static FixtureFace RestrictedRegular { get; } =
        new(
            "RendlioFixtureRestricted-Regular.ttf",
            RestrictedFamily,
            Bold: false,
            Italic: false,
            FsTypeRestricted);

    /// <summary>
    /// <see cref="CjkDetect"/>'s one face: <see cref="CjkFamily"/> Regular, installable, covering
    /// <see cref="CjkCoverage"/> and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Purpose-built, not a subset of anything.</b> Written byte by byte through
    /// <see cref="SyntheticSfnt"/> from the sfnt format, deriving nothing from any third-party
    /// font — so no upstream licence attaches to it and it needs no provenance row. The same
    /// decision, and the same reasoning, as <see cref="SansRegular"/>: vendoring even a subset of
    /// Noto Sans CJK would put a font in the tree whose licence and derivation a reader has to
    /// check, for a file whose only job is to answer one family request with ten glyphs.
    /// </para>
    /// <para>
    /// <b>It constrains the fixture, never the product.</b> FS-06 §10's "no CJK font is bundled"
    /// binds what ships; this face is test data standing in for the guidance §10 documents ("place
    /// Noto Sans CJK … in <c>--fonts-dir</c>"), and it lives under <c>spec/fixtures/</c>, which no
    /// distribution carries.
    /// </para>
    /// </remarks>
    internal static FixtureFace CjkRegular { get; } =
        new(
            "RendlioFixtureCjk-Regular.ttf",
            CjkFamily,
            Bold: false,
            Italic: false,
            FsTypeInstallable,
            CjkCoverage);

    /// <summary>The cells of <see cref="CjkFallback"/>, all of them in Calibri.</summary>
    /// <remarks>
    /// A Chinese and a Japanese text, a Korean one with a blank between two words, an ordinary cell with one
    /// Chinese letter in it, a text with a letter in the middle that no font here has, and one without such
    /// letters.
    /// </remarks>
    internal static IReadOnlyList<string> CjkFallbackCells { get; } =
        ["客户价格表", "ひらカタ中文", "고객 가격표", "Nr. 中 10", "中㐀文", "ascii"];

    /// <summary>
    /// The first font of <see cref="EastCollection"/> that has letters: Japanese ones and most of those of the
    /// Chinese text, but not its second, <c>户</c>.
    /// </summary>
    internal static FixtureFace EastOne { get; } =
        new("", "Rendlio Fixture East One", Bold: false, Italic: false, FsTypeInstallable, "ひらカタ中价客文格表", SyntheticStyleOutlineUnits);

    /// <summary>The other one: the whole Chinese text, and the Korean one.</summary>
    internal static FixtureFace EastTwo { get; } =
        new("", "Rendlio Fixture East Two", Bold: false, Italic: false, FsTypeInstallable, "价客户格表가객격고표", SyntheticStyleOutlineUnits);

    /// <summary>
    /// <see cref="CjkFallback"/>'s one file, a collection of three fonts. The first has digits only: whoever
    /// took a collection for its first font would find no letter in it.
    /// </summary>
    internal static FixtureFace EastCollection { get; } =
        new("RendlioFixtureEast.ttc", "", Bold: false, Italic: false, FsTypeInstallable)
        {
            Members =
            [
                new("", "Rendlio Fixture East Digits", Bold: false, Italic: false, FsTypeInstallable, OutlineUnits: SyntheticStyleOutlineUnits),
                EastOne,
                EastTwo,
            ],
        };

    /// <summary>The faces one fixture's <c>fonts/</c> directory carries.</summary>
    /// <remarks>
    /// <para>
    /// Empty for the four FS-06 §3 fixtures and for the step-5b one, and deliberately: steps 4 and
    /// 5b are reached only when steps 1–3 have all declined, so a <c>fonts/</c> directory beside any
    /// of them would be a face that had to be proven not to answer before the substitution could be
    /// read as §3's — and, for <see cref="FamilyClassFallback"/>, a face whose own <c>OS/2</c> would
    /// then be what classified the family, which is the other branch of 5b from the one it is about.
    /// </para>
    /// <para>
    /// Empty for the two FS-06 §6 fixtures, for <see cref="VertAlignSuperSub"/> and for
    /// <see cref="SubsetDeterminism"/> for the neighbouring reason: all four are about what the
    /// bundled set does — with text, and with its own tables — so a face beside any of them would
    /// be a face that had to be proven not to answer before the result could be read as the bundled
    /// font's. For <see cref="RtlDetectM1"/> that has a second edge: a face covering Hebrew and
    /// Arabic would make the fixture's right-to-left cells draw, and the thing under test is the
    /// detection, which happens before any font is asked anything. It matters most for the
    /// subsetting fixture, because that one pins the subset's SHA-256 — a different face answering
    /// the request would move the digest rather than fail an assertion about text.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The faces.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static IReadOnlyList<FixtureFace> Faces(string fixture) => fixture switch
    {
        CjkDetect => [CjkRegular],
        CjkFallback => [EastCollection],
        FamilyClassFallback => [],
        LineBreakUax14 => [],
        ResolveFontsDir => [SansRegular],
        ResolveFsTypeRestricted => [RestrictedRegular],
        ResolveMetricSubst => [],
        ResolveAptos => [],
        ResolveLiberation => [],
        ResolveSelawikGelasio => [],
        RtlDetectM1 => [],
        ShapeKernLiga => [],
        SubsetDeterminism => [],
        SyntheticBold => [SansOutlinedRegular],
        SyntheticOblique => [SansOutlinedRegular],
        UnderlineVariants => [],
        VertAlignSuperSub => [],
        VerticalRotation255 => [],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, null),
    };

    /// <summary>The styled runs one fixture's workbook carries, in row order.</summary>
    /// <remarks>
    /// <para>
    /// The two step-1 fixtures ask for their own family in Regular and Bold, which is what makes one
    /// Regular-only <c>fonts/</c> directory exercise both halves of FS-06 §1's style rule.
    /// </para>
    /// <para>
    /// The two FS-06 §3 fixtures ask for their families in several styles apiece, because §3's
    /// "(matching style)" is part of what they pin: each of the eight requests resolves to a
    /// different face of the substitute family, so a table that mapped the family and dropped the
    /// style would show up as eight resolutions of one Regular face.
    /// </para>
    /// <para>
    /// <see cref="ShapeKernLiga"/> is the one fixture that uses both of <see cref="FixtureRun"/>'s
    /// optional halves: its cell carries <see cref="ShapedText"/> rather than a style name, because
    /// the text is what FS-06 §6 shapes, and its Bold run declares a style record no cell selects.
    /// Both are there because the committed bytes came first — the workbook's <c>sha256</c> is
    /// pinned in <c>spec/excel-verdicts.json</c> against a desktop-Excel probe, so the generator
    /// reproduces that style table and that one cell rather than moving the hash.
    /// </para>
    /// <para>
    /// <see cref="RtlDetectM1"/> uses the first half only, and asks for one family four times. The
    /// four cells are FS-06 §6.3's four cases — Hebrew (Bidi_Class R), Arabic (AL), a mixed cell
    /// with two right-to-left runs in it, and a Latin control that must stay silent — and one
    /// family across all four is what makes the difference between them the text and nothing else.
    /// </para>
    /// <para>
    /// <see cref="VertAlignSuperSub"/> asks for one family three times, once per cell, and each of
    /// its three runs carries a <see cref="FixtureRun.RichRuns"/> list instead of a string: the cell
    /// is what FS-06 §7's assertions are about, and one <c>font</c>/<c>xf</c> pair per cell is what
    /// keeps the existing run → cell → <c>cellXfs</c> index mapping true without a second rule for
    /// which style a rich cell selects. Three identical Carlito records is what a workbook whose
    /// three cells share a base format may state, and each rich run states its own <c>sz</c>
    /// regardless.
    /// </para>
    /// <para>
    /// <see cref="UnderlineVariants"/> does the same for eight cells, and for the same reason: FS-06
    /// §8's decorations are stated per rich-text run — <c>rPr/u</c> and <c>rPr/strike</c> — so a
    /// fixture whose kinds lived on the <c>cellXfs</c> entry instead could not carry a cell where one
    /// run of two is underlined, which is what its §7 cell is.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The runs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static IReadOnlyList<FixtureRun> Runs(string fixture) =>
        [.. Sheets(fixture).SelectMany(static sheet => sheet.Runs)];

    /// <summary>The sheets one fixture's workbook carries, in sheet order.</summary>
    /// <remarks>
    /// <para>
    /// The style table is workbook-wide, so <see cref="Runs"/> flattens this in the same order and
    /// <see cref="Styles"/> writes one <c>font</c> and one <c>xf</c> per entry of the flattening.
    /// A run's <c>xf</c> index is therefore its position across the whole workbook, while its row
    /// number restarts on each sheet.
    /// </para>
    /// <para>
    /// <see cref="CjkDetect"/> is the only fixture with more than one, and it needs both: FS-06
    /// §10 emits W5006 "once per sheet", so a single-sheet workbook could show the once and never
    /// the per-sheet. Sheet one carries two CJK cells (one W5006 covers both) and the ASCII
    /// control; sheet two carries one CJK cell, whose W5006 is a second warning and not a
    /// suppressed repeat.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static IReadOnlyList<FixtureSheet> Sheets(string fixture) => fixture switch
    {
        CjkDetect =>
        [
            new(CjkSheet,
            [
                new(CjkFamily, Text: CjkHanHiraganaText),
                new(CjkFamily, Text: CjkKatakanaHangulText),
                new(CjkFamily, Text: AsciiControlText),
            ]),
            new(CjkSecondSheet, [new(CjkFamily, Text: CjkBopomofoText)]),
        ],
        CjkFallback =>
        [
            new(CjkSheet, [.. CjkFallbackCells.Select(static text => new FixtureRun(CalibriFamily, Text: text))]),
        ],
        LineBreakUax14 =>
        [
            new(FontsSheet,
                [.. LineBreakCells.Select(static text => new FixtureRun(ShapedFamily, Text: text))]),
        ],
        ResolveFontsDir => [new(FontsSheet, [new(SansFamily), new(SansFamily, Bold: true)])],
        SyntheticBold =>
        [
            new(FontsSheet,
            [
                new(SansFamily, Text: SyntheticStyleText),
                new(SansFamily, Bold: true, Text: SyntheticStyleText),
                new(SansFamily, Bold: true, Text: SyntheticStyleText, SizePt: SyntheticStyleSecondSizePt),
            ]),
        ],
        SyntheticOblique =>
        [
            new(FontsSheet,
            [
                new(SansFamily, Text: SyntheticStyleText),
                new(SansFamily, Italic: true, Text: SyntheticStyleText),
                new(SansFamily, Bold: true, Italic: true, Text: SyntheticStyleText),
            ]),
        ],
        ResolveFsTypeRestricted =>
            [new(FontsSheet, [new(RestrictedFamily), new(RestrictedFamily, Bold: true)])],
        ResolveMetricSubst =>
        [
            new(FontsSheet,
            [
                new(CalibriFamily),
                new(CalibriFamily, Bold: true),
                new(CalibriFamily, Italic: true),
                new(CalibriFamily, Bold: true, Italic: true),
                new(CambriaFamily),
                new(CambriaFamily, Bold: true),
                new(CambriaFamily, Italic: true),
                new(CambriaFamily, Bold: true, Italic: true),
            ]),
        ],
        ResolveAptos =>
        [
            new(FontsSheet,
            [
                new(AptosFamily),
                new(AptosFamily, Bold: true),
                new(AptosNarrowFamily),
                new(AptosNarrowFamily, Italic: true),
            ]),
        ],
        ResolveLiberation =>
        [
            new(FontsSheet,
            [
                new(ArialFamily),
                new(ArialFamily, Bold: true),
                new(ArialFamily, Italic: true),
                new(ArialFamily, Bold: true, Italic: true),
                new(HelveticaFamily),
                new(TimesNewRomanFamily),
                new(TimesNewRomanFamily, Bold: true),
                new(TimesNewRomanFamily, Italic: true),
                new(TimesNewRomanFamily, Bold: true, Italic: true),
                new(CourierNewFamily),
                new(CourierNewFamily, Bold: true),
                new(CourierNewFamily, Italic: true),
                new(CourierNewFamily, Bold: true, Italic: true),
            ]),
        ],
        ResolveSelawikGelasio =>
        [
            new(FontsSheet,
            [
                new(SegoeUiFamily),
                new(SegoeUiFamily, Bold: true),
                new(SegoeUiFamily, Italic: true),
                new(SegoeUiFamily, Bold: true, Italic: true),
                new(GeorgiaFamily),
                new(GeorgiaFamily, Bold: true),
                new(GeorgiaFamily, Italic: true),
                new(GeorgiaFamily, Bold: true, Italic: true),
            ]),
        ],
        FamilyClassFallback =>
        [
            new(FontsSheet,
            [
                new(GaramondFamily),
                new(GaramondFamily, Bold: true),
                new(ConsolasFamily),
                new(TwCenMtFamily),
            ]),
        ],
        RtlDetectM1 =>
        [
            new(FontsSheet,
            [
                new(ShapedFamily, Text: HebrewText),
                new(ShapedFamily, Text: ArabicText),
                new(ShapedFamily, Text: MixedText),
                new(ShapedFamily, Text: ControlText),
            ]),
        ],
        ShapeKernLiga =>
        [
            new(FontsSheet,
            [
                new(ShapedFamily, Text: ShapedText),
                new(ShapedFamily, Bold: true, Cell: false),
            ]),
        ],
        SubsetDeterminism => [new(FontsSheet, [new(ShapedFamily, Text: SubsetText)])],
        UnderlineVariants =>
        [
            new(FontsSheet, [.. UnderlineCells.Select(static cell => UnderlineRun(cell))]),
        ],
        VertAlignSuperSub =>
        [
            new(FontsSheet,
                [.. VertAlignCells.Select(static cell => new FixtureRun(ShapedFamily, RichRuns: cell))]),
        ],
        VerticalRotation255 =>
        [
            new(FontsSheet,
                [new(ShapedFamily, Text: VerticalStackText, TextRotation: VerticalTextRotation)]),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, null),
    };

    /// <summary>
    /// How one <see cref="UnderlineVariants"/> cell is spelled in the workbook: on the cell font when
    /// the whole cell asks for one thing, as rich-text runs when it does not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Excel-faithfulness, and for the accounting kinds a correctness requirement.</b> A workbook
    /// states a style that covers a whole cell on the <c>cellXfs</c> entry's <c>font</c> record, and
    /// that is the only place desktop Excel draws an accounting underline from: measured on build
    /// 16.0.20326, <c>&lt;u val="singleAccounting"/&gt;</c> inside a rich-text run's <c>rPr</c> is read
    /// back by the object model and <b>drawn as nothing at all</b>, while the same token on the cell
    /// font draws a full-width rule. A fixture whose two accounting cells stated it per run would
    /// therefore show nothing there in Excel. The fixture's <c>README.md</c> §Excel records the observation and the follow-up it
    /// belongs to.
    /// </para>
    /// <para>
    /// Derived from the declaration rather than flagged beside it, so the two cannot drift: a cell of
    /// one baseline-aligned run is one style and goes on the font; anything else — today the §7 cell,
    /// whose second run alone is raised and decorated — has to be rich text, because a cell font
    /// cannot say "this half".
    /// </para>
    /// </remarks>
    /// <param name="cell">One of <see cref="UnderlineCells"/>.</param>
    /// <returns>The run, and so the <c>font</c>, <c>xf</c> and cell the generator writes for it.</returns>
    private static FixtureRun UnderlineRun(IReadOnlyList<FixtureRichRun> cell) =>
        cell is [{ VertAlign: VertAlignKind.Baseline } only]
            ? new FixtureRun(
                ShapedFamily,
                Text: only.Text,
                SizePt: only.SizePt,
                Underline: only.Underline,
                Strike: only.Strike)
            : new FixtureRun(ShapedFamily, RichRuns: cell);

    /// <summary>
    /// Every committed file of one fixture, as repo-relative-within-the-fixture paths.
    /// </summary>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>Forward-slashed relative path and bytes, in a fixed order.</returns>
    internal static IReadOnlyList<(string Path, byte[] Bytes)> Files(string fixture)
    {
        List<(string Path, byte[] Bytes)> files = [("input.xlsx", Workbook(fixture))];
        foreach (FixtureFace face in Faces(fixture))
        {
            files.Add((FontsDirectory + "/" + face.FileName, Font(face)));
        }

        return files;
    }

    /// <summary>
    /// Writes one face byte by byte: the ten tables a complete TrueType file carries, in the
    /// ascending tag order the format requires.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every glyph is empty — <c>loca</c> is all zeroes — because nothing about FS-06 §1 turns on
    /// an outline. The tables that do carry something are the ones resolution reads: <c>name</c>
    /// (IDs 16 and 1), <c>OS/2</c> (<c>fsType</c> and <c>fsSelection</c>) and <c>head</c>
    /// (<c>macStyle</c>, agreeing with <c>fsSelection</c> as the format asks), plus the five FS-06
    /// §4's MDW formula needs so that a face from these directories can be measured like any other.
    /// </para>
    /// <para>
    /// An empty outline is a drawn glyph as far as shaping is concerned: HarfBuzz answers the
    /// <c>cmap</c>'s glyph id, and a non-zero id is exactly what FS-06 §6.4 and §10 read as
    /// "covered". So the <c>cmap</c> is the whole of a fixture face's coverage, which is what
    /// <see cref="FixtureFace.Covers"/> writes.
    /// </para>
    /// </remarks>
    /// <param name="face">The face to write.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Font(FixtureFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (face.Members.Count > 0)
        {
            return SyntheticSfnt.Collection([.. face.Members.Select(Font)]);
        }

        // The two style sources agree, as the format asks a font tool to make them: fsSelection is
        // what FS-06 §1's matcher reads here, and a face whose macStyle contradicted it would be
        // pinning this reader's precedence rather than the rule the fixture is about.
        int fsSelection = (face.Bold ? FsSelectionBold : 0)
            | (face.Italic ? FsSelectionItalic : 0);
        fsSelection = fsSelection == 0 ? FsSelectionRegular : fsSelection;
        int macStyle = (face.Bold ? MacStyleBold : 0) | (face.Italic ? MacStyleItalic : 0);

        ushort[] advances = new ushort[GlyphCount];
        Array.Fill(advances, Advance);

        byte[] family = SyntheticSfnt.Utf16(face.Family);
        byte[] name = SyntheticSfnt.NameTable(
            (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, 1, family),
            (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, 2, SyntheticSfnt.Utf16(StyleName(face))),
            (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, 16, family));

        return Face(
            name,
            face.FsType,
            fsSelection,
            macStyle,
            face.Bold ? 700 : 400,
            advances,
            face.Covers ?? DefaultCoverage,
            outlineUnits: face.OutlineUnits);
    }

    /// <summary>
    /// The glyph id one covered character gets — its 1-based position in the coverage string, the
    /// <c>.notdef</c> at 0 having taken the first slot.
    /// </summary>
    /// <remarks>
    /// The assertions read this rather than a captured number, so "the face drew it" is a claim
    /// about the <c>cmap</c> this generator wrote and not about whatever the shaper returned.
    /// </remarks>
    /// <param name="face">The face.</param>
    /// <param name="character">A character the face covers.</param>
    /// <returns>The glyph id.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The face does not cover the character.</exception>
    internal static ushort GlyphOf(FixtureFace face, char character)
    {
        ArgumentNullException.ThrowIfNull(face);

        string coverage = face.Covers ?? DefaultCoverage;
        int index = coverage.IndexOf(character, StringComparison.Ordinal);
        return index < 0
            ? throw new ArgumentOutOfRangeException(nameof(character), character, null)
            : (ushort)(index + 1);
    }

    /// <summary>
    /// One format 4 <c>cmap</c> segment per maximal contiguous run of the coverage string, mapping
    /// it onto a contiguous glyph range.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The coverage is ascending and duplicate-free by contract, so consecutive code points share
    /// one segment and everything else starts a new one. Ten scattered CJK characters come out as
    /// nine segments; the ten digits come out as one, which is why the faces that predate this
    /// method still write the bytes they always did.
    /// </para>
    /// <para>
    /// <b>The contract is checked, not assumed.</b> Format 4's segments must ascend because every
    /// reader binary-searches them, and a reader that lands outside a mis-ordered segment answers
    /// <c>.notdef</c> — a font that is silently missing some of its own glyphs, which for a fixture
    /// about coverage would read as the engine's finding rather than the fixture's fault. Two
    /// characters whose spellings look adjacent need not be (U+30AB sorts <em>before</em> U+3105),
    /// so this is exactly the mistake a human writing the constant makes.
    /// </para>
    /// </remarks>
    /// <param name="coverage">The characters, ascending.</param>
    /// <returns>The segments, in ascending order as format 4 requires.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The characters do not strictly ascend.</exception>
    private static (int First, int Last, int StartGlyph)[] CoverageSegments(string coverage)
    {
        for (int index = 1; index < coverage.Length; index++)
        {
            if (coverage[index] <= coverage[index - 1])
            {
                throw new ArgumentOutOfRangeException(
                    nameof(coverage),
                    coverage,
                    $"A face's coverage must strictly ascend; U+{(int)coverage[index]:X4} follows "
                    + $"U+{(int)coverage[index - 1]:X4}.");
            }
        }

        List<(int First, int Last, int StartGlyph)> segments = [];
        int start = 0;

        for (int index = 1; index <= coverage.Length; index++)
        {
            if (index < coverage.Length && coverage[index] == coverage[index - 1] + 1)
            {
                continue;
            }

            segments.Add((coverage[start], coverage[index - 1], start + 1));
            start = index;
        }

        return [.. segments];
    }

    /// <summary>
    /// The same face over a <c>name</c> table the caller wrote — for the assertions whose subject
    /// is which name records FS-06 §1 matches on.
    /// </summary>
    /// <param name="name">The <c>name</c> table, from <see cref="SyntheticSfnt.NameTable"/>.</param>
    /// <param name="fsType"><c>OS/2.fsType</c>.</param>
    /// <param name="fsSelection"><c>OS/2.fsSelection</c>.</param>
    /// <param name="macStyle"><c>head.macStyle</c>.</param>
    /// <param name="weightClass"><c>OS/2.usWeightClass</c>.</param>
    /// <param name="familyClass">
    /// <c>OS/2.sFamilyClass</c>, the whole <c>int16</c> — FS-06 §1 step 5b reads its high byte.
    /// 0, "no classification", is what every fixture face that does not care about 5b states.
    /// </param>
    /// <param name="panose">
    /// The ten <c>OS/2.panose</c> bytes, or null for an all-zero one — also step 5b's, and also
    /// silent by default.
    /// </param>
    /// <returns>The font file.</returns>
    internal static byte[] FaceNamed(
        byte[] name,
        int fsType = FsTypeInstallable,
        int fsSelection = FsSelectionRegular,
        int macStyle = 0,
        int weightClass = 400,
        int familyClass = 0,
        byte[]? panose = null)
    {
        ushort[] advances = new ushort[GlyphCount];
        Array.Fill(advances, Advance);
        return Face(
            name,
            fsType,
            fsSelection,
            macStyle,
            weightClass,
            advances,
            DefaultCoverage,
            familyClass,
            panose);
    }

    /// <summary>
    /// The <c>glyf</c> table of a fixture face: nothing at all, or one square contour per glyph.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Empty is the default and stays the default.</b> Nothing about FS-06 §1 turns on an
    /// outline — a non-zero glyph id is what §6.4 and §10 read as "covered" — so every fixture
    /// written before RE-1150 asks for no outline and its committed bytes are unchanged by this
    /// parameter existing.
    /// </para>
    /// <para>
    /// <b>What needs one is FS-06 §14.</b> An emboldening is a stroke laid over a filled outline
    /// and an oblique is a shear of one, so a face whose glyphs are empty renders the two fixtures
    /// of §14 to the same bytes as a face that synthesises nothing — the pages agree because there
    /// is no ink in either, which is not the agreement the fixture is claiming. A square is enough
    /// and is the right shape: it has the vertical edges a shear displaces and the corners the
    /// §14.1 round join exists for.
    /// </para>
    /// <para>
    /// Every glyph gets the same record, <c>.notdef</c> included, so the short <c>loca</c> above
    /// can index them by multiplication. The square is drawn from the origin, so at
    /// <see cref="Advance"/> 500 in a <see cref="UnitsPerEm"/> of 1000 a 400-unit square leaves a
    /// fifth of the advance clear between neighbours — wider than the <c>1/32</c> em §14.1 adds, so
    /// an emboldened row of them still reads as separate glyphs.
    /// </para>
    /// </remarks>
    /// <param name="outlineUnits">The square's side in design units, or 0 for empty glyphs.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] Glyf(int outlineUnits)
    {
        if (outlineUnits == 0)
        {
            return [];
        }

        byte[] glyph = SyntheticSfnt.SimpleGlyph(outlineUnits);
        byte[] glyf = new byte[glyph.Length * GlyphCount];
        for (int index = 0; index < GlyphCount; index++)
        {
            glyph.CopyTo(glyf, index * glyph.Length);
        }

        return glyf;
    }

    private static byte[] Face(
        byte[] name,
        int fsType,
        int fsSelection,
        int macStyle,
        int weightClass,
        ushort[] advances,
        string coverage,
        int familyClass = 0,
        byte[]? panose = null,
        int outlineUnits = 0)
    {
        // GlyphCount is what maxp, hhea and hmtx declare, and the cmap maps one glyph per covered
        // character above .notdef — so a coverage of another length would write a face whose tables
        // disagree with each other. Caught here rather than left to a reader of the bytes.
        if (coverage.Length + 1 != GlyphCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(coverage),
                coverage.Length,
                $"A fixture face covers {GlyphCount - 1} characters, one per glyph above .notdef.");
        }

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType, fsSelection, weightClass, familyClass, panose)),
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(CoverageSegments(coverage))))),
            ("glyf", Glyf(outlineUnits)),
            ("head", SyntheticSfnt.Head(UnitsPerEm, macStyle)),
            ("hhea", SyntheticSfnt.Hhea(GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(advances)),
            ("loca", outlineUnits == 0
                ? SyntheticSfnt.Loca(GlyphCount)
                : SyntheticSfnt.Loca(GlyphCount, SyntheticSfnt.SimpleGlyph(outlineUnits).Length)),
            ("maxp", SyntheticSfnt.Maxp(GlyphCount)),
            ("name", name),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>A UTF-16BE Windows BMP <c>name</c> record, in English (US).</summary>
    /// <param name="nameId">The name id.</param>
    /// <param name="text">The string.</param>
    /// <returns>The record.</returns>
    internal static (int Platform, int Encoding, int Language, int NameId, byte[] Text) WindowsName(
        int nameId,
        string text) =>
        (WindowsPlatform, WindowsBmpEncoding, EnglishUnitedStates, nameId, SyntheticSfnt.Utf16(text));

    /// <summary>A Mac OS Roman Macintosh <c>name</c> record, in English.</summary>
    /// <param name="nameId">The name id.</param>
    /// <param name="text">The string; ASCII only.</param>
    /// <returns>The record.</returns>
    internal static (int Platform, int Encoding, int Language, int NameId, byte[] Text) MacintoshName(
        int nameId,
        string text) =>
        (SyntheticSfnt.MacintoshPlatform, 0, 0, nameId, SyntheticSfnt.MacRoman(text));

    /// <summary><c>name</c> ID 2 — the subfamily, spelled as a font tool would.</summary>
    /// <param name="face">The face.</param>
    /// <returns>The subfamily name.</returns>
    private static string StyleName(FixtureFace face) => StyleName(face.Bold, face.Italic);

    /// <summary>One style's name, spelled as a font tool spells <c>name</c> ID 2.</summary>
    /// <param name="bold">Whether the style is bold.</param>
    /// <param name="italic">Whether the style is italic.</param>
    /// <returns>The style name.</returns>
    private static string StyleName(bool bold, bool italic) => (bold, italic) switch
    {
        (true, true) => "Bold Italic",
        (true, false) => "Bold",
        (false, true) => "Italic",
        (false, false) => "Regular",
    };

    /// <summary>
    /// The fixture's workbook: its sheets, one style record per <see cref="Runs"/> entry naming
    /// that run's family and style, and one cell per run that asks for one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing reads it yet. FS-01 §6 turns a style record into the <see cref="FontKey"/> FS-06 §1
    /// resolves and FS-03 places the result, and neither is merged, so this front's assertions
    /// drive <see cref="FontResolver"/> directly and this workbook is the input the end-to-end
    /// assertion will use when they are. Each fixture's <c>README.md</c> says so, and the ledger
    /// row in <c>spec/excel-verdicts.json</c> pins what desktop Excel does with the bytes
    /// meanwhile.
    /// </para>
    /// <para>
    /// The parts come out in one fixed order, and a one-sheet fixture writes exactly the bytes it
    /// wrote before this method learned about several: relationship ids run <c>rId1..rIdN</c> over
    /// the worksheets and then styles and theme, which for N = 1 is the sequence the five committed
    /// workbooks already carry. That matters because each of their <c>sha256</c>s is pinned in
    /// <c>spec/excel-verdicts.json</c> against a desktop-Excel probe, and moving one would mean
    /// re-probing a fixture nothing about this change touches.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id, from <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<FixtureSheet> sheets = Sheets(fixture);

        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets.Count)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count)),
        ];

        int firstRun = 0;
        for (int index = 0; index < sheets.Count; index++)
        {
            entries.Add(ZipEntrySpec.Text(SheetPart(index), Worksheet(sheets[index].Runs, firstRun)));
            firstRun += sheets[index].Runs.Count;
        }

        entries.Add(ZipEntrySpec.Text("xl/styles.xml", Styles(Runs(fixture))));
        entries.Add(ZipEntrySpec.Text("xl/theme/theme1.xml", Theme()));
        return ZipBuilder.BuildStored(entries);
    }

    /// <summary>The package path of one worksheet part, 0-based.</summary>
    /// <param name="index">The sheet's position in <see cref="Sheets"/>.</param>
    /// <returns>The forward-slashed part name, without a leading slash.</returns>
    private static string SheetPart(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{index + 1}.xml");

    private static string ContentTypes(int sheetCount)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        List<(string Part, string Type)> parts = [("/xl/workbook.xml", WorkbookType)];
        for (int index = 0; index < sheetCount; index++)
        {
            parts.Add(("/" + SheetPart(index), WorksheetType));
        }

        parts.Add(("/xl/styles.xml", StylesType));
        parts.Add(("/xl/theme/theme1.xml", ThemeType));

        foreach ((string part, string type) in parts)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels(int sheetCount)
    {
        List<(string Id, string Type, string Target)> relationships = [];
        for (int index = 0; index < sheetCount; index++)
        {
            relationships.Add((RelationshipId(index), "worksheet", $"worksheets/sheet{index + 1}.xml"));
        }

        relationships.Add((RelationshipId(sheetCount), "styles", "styles.xml"));
        relationships.Add((RelationshipId(sheetCount + 1), "theme", "theme/theme1.xml"));

        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");
        foreach ((string id, string type, string target) in relationships)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{id}" Type="{Relationships}/{type}" Target="{target}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    /// <summary>The workbook-relationship id at one 0-based position: <c>rId1</c>, <c>rId2</c>, …</summary>
    /// <param name="index">The position.</param>
    /// <returns>The id.</returns>
    private static string RelationshipId(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");

    private static string WorkbookPart(IReadOnlyList<FixtureSheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets>""");
        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{sheets[index].Name}" sheetId="{index + 1}" r:id="{RelationshipId(index)}"/>""");
        }

        xml.Append("</sheets></workbook>");
        return xml.ToString();
    }

    /// <summary>
    /// One cell down column A per run that asks for one, each carrying the <c>cellXfs</c> index of
    /// its own style and, by default, the style's name as its text — so the sheet reads as what it
    /// asks for when it is opened.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A run with <see cref="FixtureRun.Cell"/> false is skipped here and still counted in
    /// <see cref="Styles"/>, so the two indices part company: the <c>xf</c> a cell names is its own
    /// run's, while the rows stay consecutive from 1. They coincide for every fixture that skips
    /// nothing, which is every fixture but <see cref="ShapeKernLiga"/>.
    /// </para>
    /// <para>
    /// The style table is workbook-wide and the rows are the sheet's, so a second sheet's cells
    /// name <c>xf</c> indices that carry on from the first sheet's while their rows start again at
    /// 1. <paramref name="firstRun"/> is what carries the one across; it is 0 for every fixture
    /// with a single sheet, which is why their bytes do not move.
    /// </para>
    /// </remarks>
    /// <param name="runs">The sheet's runs, in row order.</param>
    /// <param name="firstRun">How many runs earlier sheets of this workbook contributed.</param>
    /// <returns>The worksheet part.</returns>
    private static string Worksheet(IReadOnlyList<FixtureRun> runs, int firstRun)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}"><sheetData>""");
        int row = 0;
        for (int index = 0; index < runs.Count; index++)
        {
            if (!runs[index].Cell)
            {
                continue;
            }

            // Row and xf indices are 1-based here for the same reason: row 1 is the first row, and
            // cellXfs index 0 is the Normal style every fixture keeps unused at the top.
            row++;
            int xf = firstRun + index + 1;
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<row r="{row}"><c r="A{row}" s="{xf}" t="inlineStr">{InlineString(runs[index])}</c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One cell's inline string: a single <c>&lt;t&gt;</c>, or the <c>&lt;r&gt;</c> sequence a
    /// rich-text cell carries (FS-01 §5, §6.4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The <c>rPr</c> children are written in Excel's own order for a rich run — the toggle first,
    /// then <c>sz</c>, <c>color</c>, <c>rFont</c>, <c>family</c> — for the reason
    /// <see cref="Styles"/>'s <c>font</c> order is what it is: the point of these packages is that
    /// Excel has no reason to repair them (<c>spec/fixtures/README.md</c> §3). <c>CT_RPrElt</c> is an
    /// unbounded choice and would admit any order, so this is Excel-faithfulness rather than schema
    /// compliance.
    /// </para>
    /// <para>
    /// A <see cref="VertAlignKind.Baseline"/> run writes no <c>vertAlign</c> element. An absent one
    /// is how a workbook says "on the baseline", and writing <c>val="baseline"</c> instead would make
    /// the fixture assert against the one spelling Excel does not use — while
    /// <c>RichTextReader</c>'s reading of an explicit <c>baseline</c> token is FS-01's fixture to
    /// pin, not this one's. <see cref="UnderlineKind.None"/> is absent for the same reason.
    /// </para>
    /// <para>
    /// An underlined run, though, states its token even for <see cref="UnderlineKind.Single"/>, where
    /// <c>&lt;u/&gt;</c> with no <c>@val</c> would say the same thing (FS-01 §5: an element with no
    /// <c>@val</c> reads as <c>single</c>). All four kinds spelled the same way is what keeps FS-06
    /// §8's fixture about §8: one row of four spelling its kind differently from the other three
    /// would make the workbook-markup assertion read differently for that row for no geometric
    /// reason, and the <c>&lt;u/&gt;</c> reading is FS-01's fixture to pin rather than this one's —
    /// the same division of labour as the paragraph above.
    /// </para>
    /// <para>
    /// <c>xml:space="preserve"</c> is written only where the text needs it: a run whose characters
    /// begin or end with whitespace, which is FS-06 OPEN-6's trailing-space case, and nothing else.
    /// Unconditionally would have been tidier and would have moved every committed workbook's
    /// <c>sha256</c>, each of which is pinned against a desktop-Excel probe in
    /// <c>spec/excel-verdicts.json</c>.
    /// </para>
    /// </remarks>
    /// <param name="run">The run whose cell this is.</param>
    /// <returns>The <c>is</c> element.</returns>
    private static string InlineString(FixtureRun run)
    {
        if (run.RichRuns is null)
        {
            string plain = CellText(run);
            return plain.Length == plain.Trim().Length
                ? "<is><t>" + plain + "</t></is>"
                : """<is><t xml:space="preserve">""" + plain + "</t></is>";
        }

        var xml = new StringBuilder("<is>");
        foreach (FixtureRichRun rich in run.RichRuns)
        {
            xml.Append("<r><rPr>");
            if (rich.Strike)
            {
                xml.Append("<strike/>");
            }

            if (rich.Underline != UnderlineKind.None)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<u val="{UnderlineToken(rich.Underline)}"/>""");
            }

            if (rich.VertAlign != VertAlignKind.Baseline)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<vertAlign val="{VertAlignToken(rich.VertAlign)}"/>""");
            }

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sz val="{rich.SizePt}"/><color theme="1"/><rFont val="{run.Family}"/><family val="2"/>""");
            string text = rich.Text.Length == rich.Text.Trim().Length
                ? $"<t>{rich.Text}</t>"
                : $"""<t xml:space="preserve">{rich.Text}</t>""";
            xml.Append(CultureInfo.InvariantCulture, $"</rPr>{text}</r>");
        }

        xml.Append("</is>");
        return xml.ToString();
    }

    /// <summary>The <c>ST_UnderlineValues</c> token one <see cref="UnderlineKind"/> is spelled as.</summary>
    /// <param name="underline">The kind.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind has no token of its own here.</exception>
    private static string UnderlineToken(UnderlineKind underline) => underline switch
    {
        UnderlineKind.Single => "single",
        UnderlineKind.Double => "double",
        UnderlineKind.SingleAccounting => "singleAccounting",
        UnderlineKind.DoubleAccounting => "doubleAccounting",
        _ => throw new ArgumentOutOfRangeException(nameof(underline), underline, null),
    };

    /// <summary>The <c>ST_VerticalAlignRun</c> token one <see cref="VertAlignKind"/> is spelled as.</summary>
    /// <param name="vertAlign">The kind.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind has no token of its own here.</exception>
    private static string VertAlignToken(VertAlignKind vertAlign) => vertAlign switch
    {
        VertAlignKind.Superscript => "superscript",
        VertAlignKind.Subscript => "subscript",
        _ => throw new ArgumentOutOfRangeException(nameof(vertAlign), vertAlign, null),
    };

    /// <summary>
    /// What one run's cell says: whatever the run spells out, else the style alone for the two
    /// fixtures that name one family, and the family before it for the two that name more.
    /// </summary>
    /// <remarks>
    /// Three shapes rather than one, because each fixture's committed cells are pinned by SHA-256
    /// in <c>spec/excel-verdicts.json</c>. The step-1 fixtures read "Regular" and "Bold", and
    /// spelling the family into them would move the hash — a re-probe on a machine with desktop
    /// Excel for a change that alters nothing either fixture asserts.
    /// The two FS-06 §6 fixtures spell their text out, and <see cref="SubsetDeterminism"/> reads
    /// <see cref="SubsetText"/>, for the stronger reason that the text is the thing under test: a
    /// derived name would leave §6 nothing to shape, §6.3 nothing to detect, and FS-06 §11 a glyph
    /// set nobody chose.
    /// </remarks>
    /// <param name="run">The run.</param>
    /// <returns>The cell's text.</returns>
    private static string CellText(FixtureRun run) => run.Text ?? run.Family switch
    {
        SansFamily or RestrictedFamily => StyleName(run.Bold, run.Italic),
        _ => run.Family + " " + StyleName(run.Bold, run.Italic),
    };

    /// <summary>
    /// The style table: the Normal <c>font</c> at index 0 that every workbook owes, then one
    /// <c>font</c> and one <c>xf</c> per run, in the same order.
    /// </summary>
    /// <remarks>
    /// The child order inside <c>font</c> is Excel's own — <c>b</c>, <c>i</c>, <c>strike</c>,
    /// <c>u</c>, <c>sz</c>, <c>color</c>, <c>name</c>, <c>family</c> — rather than an order
    /// <c>CT_Font</c>'s unbounded choice would also admit, because the point of these packages is
    /// that Excel has no reason to repair them (<c>spec/fixtures/README.md</c> §3). The two new
    /// children sit where a desktop-Excel-written package puts them, observed on build 16.0.20326:
    /// <c>&lt;u val="singleAccounting"/&gt;&lt;sz val="20"/&gt;…</c>.
    /// </remarks>
    /// <param name="runs">The fixture's runs, in row order.</param>
    /// <returns>The styles part.</returns>
    private static string Styles(IReadOnlyList<FixtureRun> runs)
    {
        int fonts = runs.Count + 1;
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<fonts count="{fonts}">""");
        xml.Append(
            """<font><sz val="11"/><color theme="1"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font>""");
        foreach (FixtureRun run in runs)
        {
            string style = (run.Bold ? "<b/>" : string.Empty)
                + (run.Italic ? "<i/>" : string.Empty)
                + (run.Strike ? "<strike/>" : string.Empty)
                + (run.Underline == UnderlineKind.None
                    ? string.Empty
                    : string.Create(CultureInfo.InvariantCulture, $"""<u val="{UnderlineToken(run.Underline)}"/>"""));
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<font>{style}<sz val="{run.SizePt}"/><color theme="1"/><name val="{run.Family}"/><family val="2"/></font>""");
        }

        xml.Append("</fonts>");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append(
            """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append(
            """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{fonts}">""");
        xml.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        for (int index = 0; index < runs.Count; index++)
        {
            // A run that states no rotation writes the empty `xf` element the other eight fixtures
            // already carry, byte for byte — `applyAlignment` and the `alignment` child appear only
            // where one is asked for, so those workbooks' committed hashes do not move.
            int fontId = index + 1;
            if (runs[index].TextRotation is not { } rotation)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<xf numFmtId="0" fontId="{fontId}" fillId="0" borderId="0" xfId="0" applyFont="1"/>""");
                continue;
            }

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="0" fontId="{fontId}" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment textRotation="{rotation}"/></xf>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// A schema-complete theme part: a full <c>a:clrScheme</c>, an <c>a:fontScheme</c> whose two
    /// collections each carry <c>a:latin</c>, <c>a:ea</c> and <c>a:cs</c>, and an
    /// <c>a:fmtScheme</c> whose four style lists each carry
    /// <see cref="StyleMatrixMinimum"/> entries.
    /// </summary>
    /// <remarks>
    /// Every omission of those is a refusal of its own in desktop Excel —
    /// <c>spec/fixtures/README.md</c> §3 records the measurement, and five fixtures reached
    /// <c>main</c> refused before it was made. Written complete for the reason
    /// <c>STY/theme-sysclr-no-lastclr</c>'s is: so Excel has no reason to repair the package, and a
    /// refusal would therefore mean something.
    /// </remarks>
    private static string Theme()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<a:theme xmlns:a="{DrawingMl}" name="RendlioTextFixture">""");
        xml.Append("<a:themeElements>");

        xml.Append("""<a:clrScheme name="RendlioTextFixture">""");
        foreach ((string slot, string rgb) in (ReadOnlySpan<(string, string)>)[
            ("dk1", "000000"),
            ("lt1", "FFFFFF"),
            ("dk2", "44546A"),
            ("lt2", "E7E6E6"),
            ("accent1", "4472C4"),
            ("accent2", "ED7D31"),
            ("accent3", "A5A5A5"),
            ("accent4", "FFC000"),
            ("accent5", "5B9BD5"),
            ("accent6", "70AD47"),
            ("hlink", "0563C1"),
            ("folHlink", "954F72")])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{rgb}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme>");

        xml.Append("""<a:fontScheme name="RendlioTextFixture">""");
        foreach (string collection in (ReadOnlySpan<string>)["majorFont", "minorFont"])
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<a:{collection}><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:{collection}>""");
        }

        xml.Append("</a:fontScheme>");

        xml.Append("""<a:fmtScheme name="RendlioTextFixture">""");
        const string Fill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
        foreach ((string list, string entry) in (ReadOnlySpan<(string, string)>)[
            ("fillStyleLst", Fill),
            ("lnStyleLst", """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr">""" + Fill + """<a:prstDash val="solid"/></a:ln>"""),
            ("effectStyleLst", "<a:effectStyle><a:effectLst/></a:effectStyle>"),
            ("bgFillStyleLst", Fill)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"<a:{list}>");
            for (int index = 0; index < StyleMatrixMinimum; index++)
            {
                xml.Append(entry);
            }

            xml.Append(CultureInfo.InvariantCulture, $"</a:{list}>");
        }

        xml.Append("</a:fmtScheme>");
        xml.Append("</a:themeElements>");
        xml.Append("<a:objectDefaults/><a:extraClrSchemeLst/>");
        xml.Append("</a:theme>");
        return xml.ToString();
    }
}
