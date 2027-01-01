using System.Buffers;
using HarfBuzzSharp;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §6's shaping pipeline: styled runs of one visual line segment in, positioned glyphs out,
/// with every character that no font could draw reported.
/// </summary>
/// <remarks>
/// <para>
/// <b>The seven steps.</b> §6.1 character filtering (<see cref="TextFilter"/>), §6.2 script
/// itemization (<see cref="ScriptItemizer"/>), §6.3 bidi detection at M1 — no reordering, W5005
/// once per cell (<see cref="BidiClass"/>) — §6.4 font itemization with the M1 fallback chain
/// (<c>FontResolver.ResolveScriptFallback</c>), §6.5 shaping with the pinned feature set
/// (<see cref="ShapingFeatures"/>), §6.6 glyph emission, §6.7 missing-glyph reporting.
/// </para>
/// <para>
/// <b>And §10's detection.</b> The M1–M4 half of FS-06 §10 — "Han/Hiragana/Katakana/Hangul/Bopomofo
/// script runs that no resolved font covers emit W5006 once per sheet and feature
/// <c>F-TXT-cjk</c> status <c>unsupported</c>; glyphs render as <c>.notdef</c>" — is here because
/// both halves of it are already computed here: §6.2 cuts the script runs and §6.4 decides what no
/// font covered. Nothing extra is rendered for it; the <c>.notdef</c> glyphs are §6.7's, and the
/// hardened chain of §10's M5 (<c>--fallback-font</c>, <c>F-TXT-fallback-config</c>) is not this
/// type's.
/// </para>
/// <para>
/// <b>§6.3 at M1 is detection, and only detection.</b> The rule is "no reordering … render in
/// logical order, <c>dir = ltr</c>", which is what every other step here already does — so the
/// pipeline has no right-to-left branch, and adding one would be M4's UAX#9 work (embedding levels,
/// reordering, <c>dir = rtl</c> runs, the alignment flip) arriving early and unmeasured. What §6.3
/// contributes is the honest half: a cell holding a strong right-to-left character is drawn the
/// wrong way round, and the report says so at the moment the decision is made (FS-00 §3 R2).
/// </para>
/// <para>
/// <b>§7 is here too.</b> A <c>vertAlign</c> run's effective size is the size §6.6's formula scales
/// its glyphs by and the size the emitted <c>IrTextOp.SizePt</c> carries, and its shifted baseline is
/// that op's <c>YBaselinePt</c> — both of them fields of the op this stage builds, which is why the
/// reduction happens here rather than in a pass over ops that had already been emitted at the wrong
/// size. <see cref="VertAlignGeometry"/> holds the three factors and
/// <see cref="ShapedLine.RunPlacements"/> hands the pair on to §8.
/// </para>
/// <para>
/// <b>And §9's vertical stacking.</b> <see cref="ShapeVertical"/> is the rotation-255 entry point:
/// it splits a cell into grapheme clusters (<see cref="GraphemeSegmenter"/>) and runs each of them
/// through the very pipeline above as a segment of its own, which is what makes §9's "shape each
/// cluster in isolation" a property of the call graph rather than a claim about it. The three
/// placements it then applies are <see cref="VerticalStackGeometry"/>'s.
/// </para>
/// <para>
/// <b>And §11.1's union.</b> Every drawn result this type hands back is recorded into
/// <see cref="Usage"/> before it is returned, which is what carries FS-06 §11's input from the stage
/// that shapes to the host that subsets — FS-06 OPEN-18, and the one member <see cref="Measure"/>
/// deliberately does not touch.
/// </para>
/// <para>
/// <b>What it does not do.</b> Wrapping, line breaking, cell rectangles, alignment and baseline
/// placement are FS-03's: the horizontal input is one segment FS-03 has already broken, its output
/// is in the segment's own coordinates (<see cref="ShapedLine"/>), and §9's stack top and axis are
/// inputs FS-03 supplies (<see cref="VerticalStackOrigin"/>). Rotations 1–180 are FS-03's too — it
/// computes the rotated baseline and this stage only shapes horizontally (§6, closing paragraph).
/// Underline and strikethrough (§8) consume what this hands back.
/// </para>
/// <para>
/// <b>One instance per conversion, and it owns unmanaged memory.</b> Each face is opened once and
/// held (<see cref="ShapingFont"/>), so a sheet shapes thousands of runs against a handful of open
/// faces — which is also why the type is disposable. It shares the conversion's
/// <see cref="FontResolver"/> rather than making one, because the memo, the dense
/// <c>IrFontId</c> sequence and the once-per-conversion warning cadence are that resolver's and a
/// second one would restart all three.
/// </para>
/// <para>
/// <b>Determinism.</b> Nothing here reads the clock, the environment or a random source. The
/// Unicode Script property comes from HarfBuzz's own tables rather than from ICU
/// (<see cref="ScriptItemizer"/>), the shaping buffer is never handed the host's default language
/// (<see cref="ShapingFont"/>), §9's cluster boundaries come from a UAX&#160;#29 implementation that
/// is neither ICU nor host data (<see cref="GraphemeSegmenter"/>), and every list is built in text
/// order — so shaping the same runs twice produces byte-identical IR (FS-00 §3 R4).
/// </para>
/// <para>
/// <b>Thread safety.</b> Every public member takes one lock, for the reason
/// <see cref="FontResolver"/>'s do and one more: a HarfBuzz <c>hb_font_t</c> is not safe to shape
/// with from two threads at once, and the cache above shares one per face.
/// </para>
/// </remarks>
public sealed class TextShaper : IDisposable
{
    /// <summary>
    /// The detail every <c>F-TXT-shaping</c> <c>approximated</c> occurrence carries. Static,
    /// because FS-09 §6 makes <c>detail</c> describe the rule that fired rather than the
    /// occurrence — how many characters, and where, is the W5004 beside it.
    /// </summary>
    private const string MissingGlyphDetail =
        "Characters in this cell have no glyph in the chosen font or in any font that is tried after it, and are "
        + "drawn as the sign that the last of them has for a missing character. A font that has them is used when "
        + "it is in a folder given with --fonts-dir, or on this computer and allowed with --use-system-fonts.";

    /// <summary>
    /// The detail every <c>F-TXT-rtl</c> <c>unsupported</c> occurrence carries. One wording for the
    /// whole conversion, for the reason <see cref="MissingGlyphDetail"/> is one: <c>ReportBuilder</c>
    /// keeps the first non-null detail per aggregate, so a stage that varied it per occurrence would
    /// publish whichever cell happened to be shaped first. Which cells is the locations list, and
    /// how many is the count.
    /// </summary>
    /// <remarks>
    /// Required rather than optional here. FS-09 makes <c>detail</c> the carrier of the documented
    /// deviation for an <c>unsupported</c> entry, and this is the sentence a user reads when their
    /// right-to-left sheet comes out left to right — the one place the report explains what
    /// happened rather than only that something did.
    /// </remarks>
    private const string RightToLeftDetail =
        "Right-to-left text is drawn in the order it is stored in, from left to right; its right order is not "
        + "supported yet.";

    /// <summary>
    /// The detail every <c>F-TXT-cjk</c> <c>unsupported</c> occurrence carries (FS-06 §10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not optional, for an <c>unsupported</c> entry. FS-09 §3 makes <c>detail</c> the carrier of
    /// the documented deviation, and FS-09 §6 makes it describe the *rule* that fired rather than
    /// the occurrence — "the first non-null detail recorded for it" wins for the aggregate, so a
    /// stage varies the location and never the wording. One fixed sentence for the whole conversion
    /// is therefore the contract and not a convenience.
    /// </para>
    /// <para>
    /// It names the two options because they are the routes FS-06 §10 documents out of this state:
    /// no CJK font is bundled (Noto Sans CJK is ~35 MB per weight), so a covering face has to come
    /// from the user, and §6.4's chain then finds it whatever its name. It says nothing
    /// about the cell's contents, which FS-09 §5 forbids a <c>detail</c> from carrying.
    /// </para>
    /// </remarks>
    private const string UncoveredCjkDetail =
        "No available font covers this CJK text; the characters render as .notdef. Supply a "
        + "covering font with --fonts-dir (e.g. Noto Sans CJK), or allow the fonts of this computer "
        + "with --use-system-fonts.";

    /// <summary>The detail of a stacked cell that has a sign Excel turns (FS-06 §9).</summary>
    private const string TurnedSignDetail =
        "Excel turns some signs of stacked text by a quarter, among them round, square and curly brackets, the "
        + "long vowel mark and most small kana; here they are not turned.";

    /// <summary>
    /// The signs Excel turns by a quarter in stacked text (FS-06 §9): the 71 of the 360 that were measured,
    /// the same in all seven fonts.
    /// </summary>
    private static readonly SearchValues<char> TurnedInAStack = SearchValues.Create(
        "()<>[]{}"
        + "\u2010\u2015\u2025\u2026"
        + "\u2190\u2191\u2192\u2193\u2225"
        + "\u3001\u3002\u3008\u3009\u300A\u300B\u300C\u300D\u300E\u300F\u3010\u3011"
        + "\u3013\u3014\u3015\u3016\u3017"
        + "\u3041\u3043\u3045\u3047\u3049\u3063\u3083\u3085\u3087\u308E"
        + "\u30A1\u30A3\u30A5\u30A7\u30A9\u30C3\u30E3\u30E5\u30E7\u30EE\u30F5\u30F6\u30FC"
        + "\uFF08\uFF09\uFF1D\uFF3B\uFF3D\uFF3F\uFF5B\uFF5C\uFF5D\uFF5E"
        + "\uFF62\uFF63\uFF70\uFFE3");

    /// <summary>How many letters are shaped between two calls of <see cref="Checkpoint"/>, a few milliseconds of work.</summary>
    internal const int CheckpointInterval = 10_000;

    /// <summary>What a stretch of text costs besides its letters, in letters: most of a short one's time.</summary>
    private const int StretchCost = 100;

    private readonly object _gate = new();
    private readonly FontResolver _fonts;
    private readonly ReportBuilder _report;
    private readonly Dictionary<int, ShapingFont> _shapingFonts = [];

    /// <summary>
    /// FS-06 §5's metrics per <c>IrFontId</c>, read once per conversion — see
    /// <see cref="MetricsFor"/>. Beside <see cref="_shapingFonts"/> and under the same lock, but not
    /// disposable: a <see cref="FontMetrics"/> is nine numbers, where a
    /// <see cref="ShapingFont"/> holds unmanaged memory.
    /// </summary>
    private readonly Dictionary<int, FontMetrics> _metrics = [];

    /// <summary>
    /// W5006's cadence, which is per sheet rather than per cell or per conversion (FS-06 §10) — so
    /// the subject is the sheet and the ledger's lifetime is this shaper's, which is one
    /// conversion's.
    /// </summary>
    private readonly FontWarningLedger _ledger = new();

    private int _sinceCheckpoint;
    private bool _disposed;

    /// <summary>
    /// Creates a shaper for one conversion.
    /// </summary>
    /// <param name="fonts">
    /// The conversion's font resolver (FS-06 §1). Its ids, its memo and its warning cadence are
    /// shared with everything else that resolves a font in the same run.
    /// </param>
    /// <param name="report">
    /// The run's accumulator. Its message table must carry <see cref="TextWarnings.Messages"/>, or
    /// the first W5004 throws.
    /// </param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public TextShaper(FontResolver fonts, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(report);
        _fonts = fonts;
        _report = report;
    }

    /// <summary>
    /// Called again and again while text is shaped, to draw it or only to measure it: where the host looks
    /// whether the run is cancelled or over a limit (FS-12 §6). What it throws ends the call.
    /// </summary>
    /// <remarks>
    /// Here and not with those who ask for text, because one cell or one shape can hold more letters than the
    /// time of a run allows. When it is called depends on the letters alone, so two runs look at the same places.
    /// </remarks>
    public Action? Checkpoint { get; init; }

    /// <summary>Counts a stretch of text that is about to be worked on, and calls <see cref="Checkpoint"/> when enough has gone by.</summary>
    /// <param name="letters">
    /// Its length. The shaper counts what it shapes itself; a caller counts what it measures another way, as a cell's
    /// text in Excel's own widths.
    /// </param>
    public void Count(int letters)
    {
        lock (_gate)
        {
            _sinceCheckpoint += StretchCost + letters;
            if (_sinceCheckpoint >= CheckpointInterval)
            {
                _sinceCheckpoint = 0;
                Checkpoint?.Invoke();
            }
        }
    }

    /// <summary>
    /// FS-06 §11.1's union for this conversion: every gid every drawn shaping used, per
    /// <c>IrFontId</c>, with the §11.6 cluster maps beside them. The host reads it after LAYOUT and
    /// hands it to <see cref="FontSubsetter.SubsetAll"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The shaper owns it because the shaper produces it — FS-06 OPEN-18.</b> §11.1 subsets "over
    /// the union of gids used in the whole document", and this type is what turns text into gids, so
    /// an accumulator fed here is complete by construction: every route that draws goes through
    /// <see cref="Shape"/>, <see cref="ShapeCell"/> or <see cref="ShapeVertical"/>, and each records
    /// before it returns. The alternative — a union the layout stage collects and carries on FS-03
    /// §13's <c>LayoutResult</c> — is complete only while every text-producing layer remembers to
    /// add, and a layer that forgets ships a PDF whose subset is missing gids the page draws. That
    /// failure is silent at the seam and visible to the reader as <c>.notdef</c> boxes.
    /// </para>
    /// <para>
    /// <b>One per conversion, because one shaper is per conversion.</b> The cadence
    /// <see cref="GlyphUsage"/> requires is the cadence this type already has (see the remarks
    /// above, and <c>LayoutInputs.Shaper</c>), so the union outlives the calls without anyone
    /// arranging for it to. It also outlives <see cref="Dispose"/>: the faces close, the union is
    /// nine collections and stays readable, which is what lets a host subset after the shaping is
    /// over.
    /// </para>
    /// <para>
    /// <b><see cref="Measure"/> records nothing, and the asymmetry is deliberate.</b> That entry
    /// point exists for text a caller may never draw — FS-03 §8.1's hash rule measures a display the
    /// <c>#</c> repeats then replace, §8.7 reshapes at up to twenty candidate sizes — so recording
    /// it would retain gids no page paints. Over-retention is a size cost and it moves the §11.5
    /// tag, which is deterministic either way; <b>under</b>-retention is the fidelity defect this
    /// design exists to prevent, and the two are not symmetric. The caller shapes what it finally
    /// draws through <see cref="Shape"/> or <see cref="ShapeCell"/>, and that call is what the union
    /// sees.
    /// </para>
    /// </remarks>
    public GlyphUsage Usage { get; } = new();

    /// <summary>
    /// Shapes one visual line segment that is the whole of its cell (FS-06 §6).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The common case, and the FS's own input: "one visual line segment … consisting of styled
    /// runs". A cell FS-03 wrapped over several segments goes through
    /// <see cref="ShapeCell(IReadOnlyList{IReadOnlyList{StyledRun}}, ReportLocation, CellOccasion)"/>
    /// instead, because §6.7 counts missing glyphs per cell and a count cannot be reported before
    /// the last segment has been shaped.
    /// </para>
    /// <para>
    /// <b>This is a drawing call, so it records.</b> The segment's glyphs are added to
    /// <see cref="Usage"/> — FS-06 §11.1's union for the conversion — before the result comes back.
    /// <see cref="Measure"/> is the entry point for a segment the caller may not draw, and it adds
    /// nothing.
    /// </para>
    /// <para>
    /// <b>And it takes no <see cref="CellOccasion"/>, which its two siblings do.</b> A caller that
    /// draws one text on several pages has one segment and passes its occasion to
    /// <see cref="ShapeCell"/>, as FS-03 §8's cells and §11's headers and footers do.
    /// </para>
    /// </remarks>
    /// <param name="runs">The segment's styled runs, in logical order. May be empty.</param>
    /// <param name="location">The cell the runs came from — where the report should say this happened.</param>
    /// <returns>The shaped segment.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/> or <paramref name="location"/> is <see langword="null"/>, or a run
    /// is.
    /// </exception>
    /// <exception cref="ArgumentException">A run carries no text, no font key, or no family.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A run's size is not a finite number greater than zero, or its <c>vertAlign</c> is not a defined
    /// value.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper has been disposed.</exception>
    public ShapedLine Shape(IReadOnlyList<StyledRun> runs, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(runs);
        return ShapeCell([runs], location).Lines[0];
    }

    /// <summary>
    /// Shapes one visual line segment for <b>measurement</b>: the glyphs, advances and placements
    /// <see cref="Shape"/> returns for the same runs, and none of the per-cell report entries.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why a second entry point.</b> FS-03 asks this stage the same question several times per
    /// cell before it draws once: §8.1's hash rule measures the formatted width and the advance of
    /// <c>#</c>, FS-02 §17's fill count measures the fill character, §8.4's indent unit measures
    /// U+0020, and §8.7's shrink-to-fit reshapes at up to twenty candidate sizes.
    /// <see cref="ShapeCell"/> writes §6.7's per-cell entries on every call — <c>F-TXT-shaping</c>,
    /// W5004 with its count, §6.3's W5005 — so measuring through it would publish one cell as
    /// several: FS-09 §6 aggregates occurrences into a <c>count</c>, and that count would then be a
    /// number of measurements rather than of cells, which is a wrong number in the compat report
    /// and not a cosmetic one. This method shapes and records nothing per cell. The caller shapes
    /// the text it finally draws through <see cref="Shape"/> or <see cref="ShapeCell"/>, once, and
    /// that call carries the cell's entries.
    /// </para>
    /// <para>
    /// <b>What still reports.</b> FS-06 §1's resolution of the run's own family: the first call of a
    /// conversion for a (family, style) writes its <c>fonts.substitutions[]</c> row and its W5xxx,
    /// whichever call that is, and none after it does, because <see cref="FontResolver"/> remembers the
    /// answer and not who asked. A <em>hop</em> to another font for characters the family lacks (§6.4) is
    /// remembered by nobody, so it is reported where it is drawn: a number whose format code carries a
    /// letter only another font has, in a column so narrow that the page shows <c>###</c>, says nothing of
    /// that font.
    /// </para>
    /// <para>
    /// A glyph no face covers is counted on the returned line
    /// (<see cref="ShapedLine.MissingGlyphCount"/>) and not reported: either the character reaches
    /// <see cref="Shape"/> in the drawn text, where §6.7 reports it once, or it is never drawn and
    /// there is nothing to report.
    /// </para>
    /// <para>
    /// <b>Nothing reaches <see cref="Usage"/> from here either</b>, on the same reading and for the
    /// same scope: FS-06 §11.1's union is over the gids the document <em>draws</em>, and the text
    /// this method shaped may never be drawn. See <see cref="Usage"/> for why the two directions of
    /// that error are not symmetric.
    /// </para>
    /// <para>
    /// Same pipeline, same lock, same output as <see cref="Shape"/> — <c>Measure(r).Ops</c> and
    /// <c>Shape(r).Ops</c> are equal for every <c>r</c>, which <c>TextShaperTests</c> pins — so the
    /// width a caller measures is the width it will draw.
    /// </para>
    /// </remarks>
    /// <param name="runs">The segment's styled runs, in logical order. May be empty.</param>
    /// <param name="location">
    /// The cell the runs came from — where FS-06 §1 should say a first resolution happened.
    /// </param>
    /// <returns>The shaped segment.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/> or <paramref name="location"/> is <see langword="null"/>, or a run
    /// is.
    /// </exception>
    /// <exception cref="ArgumentException">A run carries no text, no font key, or no family.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A run's size is not a finite number greater than zero, or its <c>vertAlign</c> is not a defined
    /// value.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper has been disposed.</exception>
    public ShapedLine Measure(IReadOnlyList<StyledRun> runs, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(location);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Validate([runs]);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return ShapeSegment(runs, location, report: false).Line;
        }
    }

    /// <summary>
    /// Shapes every visual line segment of one cell (FS-06 §6), and reports the cell's missing
    /// glyphs once (§6.7).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The cell is the unit because W5004's cadence is "one W5004 per cell with the count": a
    /// wrapped cell is several segments, and each contributes to one number. Passing the segments
    /// together is what makes that count complete without a separate end-of-cell call a caller
    /// could forget — a forgotten one would drop the warning silently, which FS-00 §10 does not
    /// allow.
    /// </para>
    /// <para>
    /// Each segment is shaped independently: no ligature, kerning pair or cluster spans a line
    /// break, because FS-03 has already decided where the text divides.
    /// </para>
    /// <para>
    /// <b>This is a drawing call, so it records.</b> Every segment's glyphs are added to
    /// <see cref="Usage"/> — FS-06 §11.1's union for the conversion — before the result comes back.
    /// A caller weighing this against <see cref="Measure"/> for text it may discard wants
    /// <see cref="Measure"/>, which adds nothing.
    /// </para>
    /// </remarks>
    /// <param name="segments">The cell's visual line segments, in visual order. May be empty.</param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <param name="occasion">
    /// Whether this call is the cell's first, and so the one its entries are recorded on (FS-06 §6's
    /// opening paragraph). <see cref="CellOccasion.First"/> by default, which is the answer every
    /// caller that draws each cell once gives; a caller that draws one cell on several pages — FS-03
    /// §8's pass — passes <see cref="CellOccasion.Repeat"/> for the later ones.
    /// </param>
    /// <returns>The shaped cell.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="segments"/> or <paramref name="location"/> is <see langword="null"/>, or a
    /// segment or run is.
    /// </exception>
    /// <exception cref="ArgumentException">A run carries no text, no font key, or no family.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A run's size is not a finite number greater than zero, or its <c>vertAlign</c> is not a defined
    /// value.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper has been disposed.</exception>
    public ShapedCell ShapeCell(
        IReadOnlyList<IReadOnlyList<StyledRun>> segments,
        ReportLocation location,
        CellOccasion occasion = CellOccasion.First)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(location);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Validate(segments);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            List<ShapedLine> lines = new(segments.Count);
            int missing = 0;
            CjkCoverage cjk = default;
            bool rightToLeft = false;
            bool vertAligned = false;
            foreach (IReadOnlyList<StyledRun> segment in segments)
            {
                (ShapedLine line, CjkCoverage segmentCjk) = ShapeSegment(segment, location, occasion == CellOccasion.First);
                lines.Add(line);
                missing += line.MissingGlyphCount;
                cjk = cjk.Merge(segmentCjk);
                rightToLeft |= line.ContainsRightToLeft;
                vertAligned |= DrewAVertAlignRun(segment, line);
            }

            // All three are per-cell aggregates, so none can be written where its decision is made:
            // §6.3's answer and §7's are settled per run and §6.7's count is complete only here.
            // Called in the FS's own step order, which nothing observable turns on — ReportBuilder
            // orders warnings by severity, then code, then location, so W5004 precedes W5005 in the
            // report whichever way round they were recorded.
            //
            // And on this cell's first occasion only — see CellOccasion. All three are worded "once
            // per cell" and a caller that draws one cell on several pages asks three times for one
            // cell's worth of decisions.
            if (occasion == CellOccasion.First)
            {
                ReportBidi(rightToLeft, location);
                Report(missing, vertAligned, location);
                ReportCjk(cjk, location);
            }

            // FS-06 §11.1's union, before the result leaves: this call is a drawn cell by
            // definition — Measure is the entry point for one that may not be — so the gids it
            // produced are gids the subset has to retain. Recording here rather than at the caller
            // is FS-06 OPEN-18; see Usage.
            var cell = new ShapedCell(lines, missing, rightToLeft);
            Usage.Add(cell);
            return cell;
        }
    }

    /// <summary>
    /// Stacks one cell's text upright, top to bottom — FS-06 §9's vertical text (Excel's rotation
    /// encoding 255).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>§9's algorithm, in its own order.</b> The text is filtered (§6.1) and split into grapheme
    /// clusters (<see cref="GraphemeSegmenter"/>); each cluster is shaped <em>in isolation</em>, as
    /// its own segment through the same §6.2–§6.7 pipeline every horizontal run takes; the vertical
    /// pitch is one <c>lineHeightPt(sizePt)</c> per cluster; each cluster is centred across the stack
    /// axis by its own shaped advance; and cluster <c>k</c>'s baseline is
    /// <c>stackTop + Ascent × sizePt + k × pitch</c>. The three placements are
    /// <see cref="VerticalStackGeometry"/>'s.
    /// </para>
    /// <para>
    /// <b>Isolation is structural, not asserted.</b> A cluster reaches HarfBuzz as a buffer holding
    /// that cluster and nothing else, so §6.5's <c>kern</c> and <c>liga</c> have no neighbour to
    /// reach. That is what §9's "no cross-cluster ligatures/kerning"
    /// asks for, and it costs one shaping call per cluster instead of one per run.
    /// </para>
    /// <para>
    /// <b>The input is the four things §9 names, not a <see cref="StyledRun"/>:</b> the text at one size in one font.
    /// A stack of several runs is <see cref="ShapeVerticalRuns"/>.
    /// </para>
    /// <para>
    /// <b>Cell-scoped reporting, exactly as <see cref="ShapeCell"/>'s.</b> One stack is one cell, so
    /// §6.7's missing-glyph count, §6.3's W5005 and §10's W5006 are aggregated over the whole stack
    /// and written once — a cluster is a unit of layout, not a unit of reporting.
    /// </para>
    /// <para>
    /// <b>And it records, as <see cref="ShapeCell"/> does.</b> The stack's glyphs and its clusters'
    /// strings are added to <see cref="Usage"/> — FS-06 §11.1's union for the conversion — before
    /// the result comes back. A stacked cell is drawn text like any other, so there is no route by
    /// which §9 can put a glyph on the page that §11's subset does not carry.
    /// </para>
    /// </remarks>
    /// <param name="text">The cell's text, as stored. May be empty; may not be <see langword="null"/>.</param>
    /// <param name="font">The family and style the style record asks for (FS-01 §6).</param>
    /// <param name="sizePt">The em size in points. Finite and greater than zero.</param>
    /// <param name="rgba">The text's colour as <c>0xRRGGBBAA</c>, already resolved to sRGB (FS-08 §4).</param>
    /// <param name="origin">
    /// FS-06 §9's <c>stackTop</c> and stack axis, in the caller's own coordinates — both inputs, and
    /// neither derived here (see <see cref="VerticalStackOrigin"/>).
    /// </param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <param name="occasion">
    /// Whether this call is the cell's first, and so the one its entries are recorded on — exactly
    /// as <see cref="ShapeCell"/>'s, and for the same reason: §6.1's repeated title band reaches a
    /// stacked cell like any other.
    /// </param>
    /// <returns>The stacked clusters and the ops that draw them.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="text"/>, <paramref name="font"/> or <paramref name="location"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no family.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sizePt"/> is not a finite number greater than zero, or
    /// <paramref name="origin"/> carries a coordinate that is not finite.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper has been disposed.</exception>
    public ShapedVerticalText ShapeVertical(
        string text,
        FontKey font,
        double sizePt,
        uint rgba,
        VerticalStackOrigin origin,
        ReportLocation location,
        CellOccasion occasion = CellOccasion.First)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        return ShapeVerticalRuns([new StyledRun(text, font, sizePt, rgba)], origin, location, occasion);
    }

    /// <summary>A stack whose letters are of several runs, each in its own font, size and colour.</summary>
    /// <param name="runs">The runs, from the top to the foot. Each is stacked at the pitch of its own font.</param>
    /// <param name="origin">Where the stack begins, and the line its letters are centred on.</param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <param name="occasion">Whether this call is the cell's first, and so the one its entries are recorded on.</param>
    /// <returns>The stacked clusters, each with the index of its run, and the ops that draw them.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/>, one of them, or <paramref name="location"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">A run carries no family.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A run's size is not a finite number greater than zero, or <paramref name="origin"/> carries a coordinate that is
    /// not finite.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The shaper has been disposed.</exception>
    public ShapedVerticalText ShapeVerticalRuns(
        IReadOnlyList<StyledRun> runs,
        VerticalStackOrigin origin,
        ReportLocation location,
        CellOccasion occasion = CellOccasion.First)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(location);
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (StyledRun run in runs)
        {
            ArgumentNullException.ThrowIfNull(run, nameof(runs));
            ArgumentNullException.ThrowIfNull(run.Font, nameof(runs));
            ValidateVertical(run.Font, run.SizePt, origin);
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            List<IrTextOp> ops = [];
            List<StackedCluster> stacked = [];
            List<ShapedLine> lines = [];
            int missing = 0;
            CjkCoverage cjk = default;
            bool rightToLeft = false;
            bool vertAligned = false;
            double topPt = origin.StackTopPt;
            double? firstPitchPt = null;

            for (int at = 0; at < runs.Count; at++)
            {
                // FS-06 §6.1 once, before §9 cuts anything: the clusters, the ops' unicode and every
                // offset this method returns all index THIS string. Filtering again inside ShapeSegment
                // below changes nothing — it drops C0 controls and replaces U+0009, so a string it has
                // already produced is a fixed point of it — which is what keeps a cluster's text the
                // same characters after the round trip.
                StyledRun styled = runs[at] with { Text = TextFilter.Filter(runs[at].Text) };
                List<GraphemeCluster> clusters = GraphemeSegmenter.Segment(styled.Text);

                // §9's pitch and first baseline are the run's, not the cluster's: one sizePt and the
                // Ascent of the font §1 resolved for the request. A cluster §6.4's chain later drew with
                // a fallback face does not move them — see ShapedVerticalText.PitchPt.
                FontMetrics metrics = MetricsFor(_fonts.Resolve(styled.Font, location));
                double pitchPt = VerticalStackGeometry.PitchPt(metrics, styled.SizePt);
                double firstBaselinePt = VerticalStackGeometry.FirstBaselinePt(topPt, metrics, styled.SizePt);
                firstPitchPt ??= pitchPt;

                for (int index = 0; index < clusters.Count; index++)
                {
                    GraphemeCluster cluster = clusters[index];
                    StyledRun run = styled with { Text = styled.Text.Substring(cluster.Start, cluster.Length) };

                    (ShapedLine line, CjkCoverage clusterCjk) = ShapeSegment([run], location, occasion == CellOccasion.First);
                    lines.Add(line);
                    missing += line.MissingGlyphCount;
                    cjk = cjk.Merge(clusterCjk);
                    rightToLeft |= line.ContainsRightToLeft;
                    vertAligned |= DrewAVertAlignRun([run], line);

                    double advancePt = line.AdvancePt;
                    double originXPt = VerticalStackGeometry.OriginXPt(origin.AxisXPt, advancePt);
                    double baselinePt = VerticalStackGeometry.BaselinePt(firstBaselinePt, index, pitchPt);
                    int firstOp = ops.Count;

                    foreach (IrTextOp op in line.Ops)
                    {
                        // op.XPt is the pen's offset inside this cluster's own segment, so a cluster
                        // §6.4 split across two faces keeps the second face's glyphs after the first's.
                        // op.YBaselinePt is what FS-06 §7 moved the run by: nothing, where it states no vertAlign.
                        ops.Add(op with { XPt = originXPt + op.XPt, YBaselinePt = baselinePt + op.YBaselinePt });
                    }

                    stacked.Add(new StackedCluster(
                        cluster.Start,
                        cluster.Length,
                        firstOp,
                        ops.Count - firstOp,
                        advancePt,
                        originXPt,
                        baselinePt)
                    {
                        Run = at,
                    });
                }

                topPt += clusters.Count * pitchPt;
            }

            // The same three per-cell reports ShapeCell writes, in the same order and for the same
            // reasons; §9 adds one entry of its own. On this cell's first occasion only, for
            // ShapeCell's reason — §9's entry is worded per cell too, a stack being one cell.
            if (occasion == CellOccasion.First)
            {
                ReportBidi(rightToLeft, location);
                Report(missing, vertAligned, location);
                ReportCjk(cjk, location);
                ReportVerticalStack(ops.Count, string.Concat(runs.Select(static run => run.Text)), location);
            }

            // FS-06 §11.1's union, for the reason ShapeCell records: a stacked cell is drawn text
            // and its glyphs are in the subset or they are missing from it.
            var stack = new ShapedVerticalText(ops, stacked, firstPitchPt ?? 0.0, missing, lines);
            Usage.Add(stack);
            return stack;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (ShapingFont font in _shapingFonts.Values)
            {
                font.Dispose();
            }

            _shapingFonts.Clear();
        }
    }

    /// <summary>
    /// FS-06 §6.7's report for one cell, and the feature entries that go with it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The entry is recorded either way. FS-09 §6 makes <c>rendered</c> what a decision that went
    /// the FS's way owes, and FS-09 §3's convert-mode filter drops it from a conversion report, so
    /// a faithful cell costs a reader nothing and <c>--diagnose</c> can still say the pipeline ran.
    /// <c>approximated</c> rather than <c>unsupported</c> when glyphs are missing: the text IS
    /// drawn, with a documented deviation, which is FS-09 §3's definition of that status.
    /// </para>
    /// <para>
    /// <c>F-TXT-vertalign</c> is <c>rendered</c> and never <c>approximated</c>, on a cell that drew
    /// at least one super/subscript run. The engine does exactly what FS-06 §7 states — reduce by
    /// <c>2/3</c>, shift by the stated fraction of the original size — so there is no deviation from
    /// the spec to declare; that §7's own factors are provisional pending OPEN-4's measurement is a
    /// property of the specification, not of this conversion, and the same reading FS-06 §6.5 already
    /// takes with OPEN-3's unverified feature set and §5 with OPEN-2's padding. A status that said
    /// otherwise would tell a user their workbook had been approximated by every open question in
    /// the FS.
    /// </para>
    /// <para>
    /// The two are independent: a cell can lose glyphs in a superscript run, and then it carries
    /// §6.7's <c>approximated</c> for the shaping and §7's <c>rendered</c> for the placement, which
    /// is what each of them actually did.
    /// </para>
    /// </remarks>
    private void Report(int missingGlyphCount, bool vertAligned, ReportLocation location)
    {
        if (vertAligned)
        {
            _report.Add(Features.F_TXT_Vertalign, FeatureStatus.Rendered, location);
        }

        if (missingGlyphCount == 0)
        {
            _report.Add(Features.F_TXT_Shaping, FeatureStatus.Rendered, location);
            return;
        }

        _report.Warn(
            TextWarnings.MissingGlyphs,
            WarningSeverity.Warn,
            [missingGlyphCount, TextWarnings.DescribeLocation(location)],
            location);
        _report.Add(Features.F_TXT_Shaping, FeatureStatus.Approximated, location, MissingGlyphDetail);
    }

    /// <summary>
    /// FS-06 §6.3's M1 report for one cell: W5005 once, and the feature entry beside it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Nothing is recorded for a cell with no right-to-left text</b> — the one place this differs
    /// from <see cref="Report"/>, which writes a <c>rendered</c> entry for a faithful cell. FS-09 §6
    /// makes <c>rendered</c> the claim that a decision went the FS's way, and <c>F-TXT-rtl</c> is
    /// "UAX#9 bidi + RTL alignment flip", which this release does not do at all. A Latin cell did
    /// not exercise it and a <c>rendered</c> row would say the engine had reordered something. So
    /// the entry exists only where the deviation does, and <c>unsupported</c> is FS-09 §3's status
    /// for a feature the engine declines rather than approximates: the reordering is not attempted,
    /// not attempted badly.
    /// </para>
    /// <para>
    /// <b>Once per cell, whatever is in the cell.</b> §6.3 says "once per cell" and the aggregate
    /// entry says the rest: two right-to-left runs inside one cell are one warning, and two cells
    /// are two warnings with two locations under one count, which is what lets a reader find them.
    /// </para>
    /// </remarks>
    /// <param name="containsRightToLeft">Whether any character of the cell was strong right-to-left.</param>
    /// <param name="location">The cell.</param>
    private void ReportBidi(bool containsRightToLeft, ReportLocation location)
    {
        if (!containsRightToLeft)
        {
            return;
        }

        _report.Warn(
            TextWarnings.RightToLeftDetected,
            WarningSeverity.Warn,
            [TextWarnings.DescribeLocation(location)],
            location);
        _report.Add(Features.F_TXT_Rtl, FeatureStatus.Unsupported, location, RightToLeftDetail);
    }

    /// <summary>
    /// FS-06 §10's report for one cell: W5006 once per sheet, and the feature entry beside it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Both cadences at once.</b> §10 states the warning's — "once per sheet" — and states
    /// nothing about the feature entry's, so the entry takes the unit this method is already
    /// called on: the cell, which is what §6.7 counts on and what FS-09 §6 aggregates locations
    /// from. A sheet of uncovered CJK is therefore one W5006 and one <c>F-TXT-cjk</c> entry whose
    /// <c>count</c> is the number of cells and whose <c>locations[]</c> names them (to FS-09 §6's
    /// twenty). One cell carrying several CJK spans is still one occurrence: the entry says a cell
    /// was not rendered faithfully, not how many runs were in it.
    /// </para>
    /// <para>
    /// <b>The warning's location is the sheet.</b> Its cadence is the sheet's, so a
    /// <c>ref</c> naming the first offending cell would put a narrower claim in FS-09 §2's
    /// structured fields than the one warning stands for — the reader would act on one cell and
    /// leave the rest. The cells are on the feature entry, which is where a per-occurrence location
    /// belongs. A location with no sheet at all keeps whatever it has, because
    /// <see cref="ReportLocation"/> cannot be built from nothing.
    /// </para>
    /// <para>
    /// <b>W5004 fires beside it, and that is deliberate.</b> §6.7's per-cell count and §10's
    /// per-sheet detection are defined independently and an uncovered CJK cell satisfies both, so
    /// both are recorded; suppressing either would be this stage deciding which of two FS rules to
    /// obey. Likewise <c>F-TXT-shaping</c> <c>approximated</c> (text drawn with a documented
    /// deviation) and <c>F-TXT-cjk</c> <c>unsupported</c> (this feature was not rendered) are two
    /// true statements about one cell under FS-09 §3's definitions.
    /// </para>
    /// <para>
    /// <c>rendered</c> when the CJK was covered: FS-09 §3 makes that "faithful per the FS rule for
    /// this feature", and §10's rule for a covered run is that a face the user has supplied draws it. FS-09 §3's
    /// convert-mode filter drops it, so a faithful workbook costs a reader nothing and
    /// <c>--diagnose</c> can still say the detection ran.
    /// </para>
    /// </remarks>
    private void ReportCjk(CjkCoverage cjk, ReportLocation location)
    {
        if (!cjk.Present)
        {
            return;
        }

        if (!cjk.Uncovered)
        {
            _report.Add(Features.F_TXT_Cjk, FeatureStatus.Rendered, location);
            return;
        }

        if (_ledger.ShouldEmit(TextWarnings.CjkTextDetected, FontWarningLedger.SheetSubject(location.Sheet)))
        {
            ReportLocation sheet = location.Sheet is { } name ? ReportLocation.ForSheet(name) : location;
            _report.Warn(
                TextWarnings.CjkTextDetected,
                WarningSeverity.Warn,
                [TextWarnings.DescribeLocation(sheet)],
                sheet);
        }

        _report.Add(Features.F_TXT_Cjk, FeatureStatus.Unsupported, location, UncoveredCjkDetail);
    }

    /// <summary>
    /// FS-06 §9's report for one vertical cell: <c>F-TXT-vertical</c>, <c>rendered</c>, or
    /// <c>approximated</c> when it has a sign Excel turns.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>rendered</c> for a stack that has none of <see cref="TurnedInAStack"/>: FS-09 §3's
    /// convert-mode filter drops a faithful entry from a conversion report, so such a cell costs a
    /// reader nothing. <b>A stack that has one is <c>approximated</c></b>, whatever its font: Excel
    /// turns that sign and §9 does not, and a long vowel mark that is not turned reads as the number
    /// one. The cell has the one entry or the other, and never both.
    /// </para>
    /// <para>
    /// <b>Only when something was drawn.</b> The occurrence is counted on emitted ops rather than on
    /// the call, the way <see cref="DrewAVertAlignRun"/> counts §7's: a cell whose text §6.1 filtered
    /// away, or whose every cluster was a default-ignorable no face has a glyph for, stacked nothing
    /// — and a <c>rendered</c> row for it would put a location in the report where nothing was
    /// placed.
    /// </para>
    /// </remarks>
    /// <param name="opCount">How many ops the stack emitted.</param>
    /// <param name="text">The stacked text, as §6.1 filtered it.</param>
    /// <param name="location">The cell.</param>
    private void ReportVerticalStack(int opCount, string text, ReportLocation location)
    {
        if (opCount == 0)
        {
            return;
        }

        if (text.AsSpan().ContainsAny(TurnedInAStack))
        {
            _report.Add(Features.F_TXT_Vertical, FeatureStatus.Approximated, location, TurnedSignDetail);
            return;
        }

        _report.Add(Features.F_TXT_Vertical, FeatureStatus.Rendered, location);
    }

    /// <summary>
    /// Whether one shaped segment actually drew a run FS-06 §7 moved — what <c>F-TXT-vertalign</c>'s
    /// occurrence is counted on.
    /// </summary>
    /// <remarks>
    /// The emitted ops rather than the styled runs, because a run whose text FS-06 §6.1 filtered away
    /// contributes no glyphs at all: recording a <c>rendered</c> occurrence for it would put a
    /// location in the report where nothing was placed. <see cref="ShapedRun.StyledRunIndex"/> is
    /// what maps an op back to the run whose <c>vertAlign</c> asked for it.
    /// </remarks>
    private static bool DrewAVertAlignRun(IReadOnlyList<StyledRun> segment, ShapedLine line)
    {
        foreach (ShapedRun shaped in line.Runs)
        {
            if (segment[shaped.StyledRunIndex].VertAlign != VertAlignKind.Baseline)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Shapes one visual line segment, and watches it for FS-06 §10's five scripts.</summary>
    private (ShapedLine Line, CjkCoverage Cjk) ShapeSegment(
        IReadOnlyList<StyledRun> runs,
        ReportLocation location,
        bool report)
    {
        List<IrTextOp> ops = [];
        List<ShapedRun> shapedRuns = [];
        double[] runAdvancesPt = new double[runs.Count];
        var runPlacements = new RunPlacement[runs.Count];
        double penPt = 0.0;
        int missing = 0;
        CjkCoverage cjk = default;
        bool rightToLeft = false;
        Count(letters: 0);

        for (int index = 0; index < runs.Count; index++)
        {
            StyledRun run = runs[index];

            // FS-06 §7, before anything is measured: the effective size is what §6.6's formula
            // scales by, so the reduction has to be settled before the first advance is computed.
            // Filled for every run, including one filtering is about to empty — see
            // ShapedLine.RunPlacements.
            RunPlacement placement = VertAlignGeometry.PlacementOf(run);
            runPlacements[index] = placement;

            // FS-06 §6.1 next, and once: every offset below — the script spans, the font spans,
            // the cluster map and IR text.unicode — indexes this string and not the stored one.
            string text = TextFilter.Filter(run.Text);
            if (text.Length == 0)
            {
                continue;
            }

            // FS-06 §6.3, and here rather than beside the report because this is where the decision
            // is: the run's characters are read, the answer is "no reordering", and everything below
            // proceeds as though the text were left-to-right. The cell's warning is written once the
            // last segment has been read (ShapeCell) — a cadence, not a second decision. A run whose
            // glyphs are all dropped still counts, because the question is about the text.
            rightToLeft |= BidiClass.ContainsStrongRightToLeft(text);

            ResolvedFont primary = _fonts.Resolve(run.Font, location);

            List<(ScriptSpan Script, List<FontRun> Runs)> spans = [];
            foreach (ScriptSpan script in ScriptItemizer.Itemize(text))
            {
                spans.Add((script, ItemizeFonts(text, script, run, primary, location, report)));
            }

            // FS-06 §6.5, once the fonts are settled: a stretch in the run's own face that holds one of the
            // signs is kerned. The stored text is asked, because a line feed is one of them.
            if (run.Kerned is null && KerningSigns.In(run.Text) is { Count: > 0 } signs)
            {
                KernStretches(text, spans, primary, signs);
            }

            foreach ((ScriptSpan script, List<FontRun> fontRuns) in spans)
            {
                // FS-06 §10's subject is the script RUN, so the question is asked once per span
                // and answered from what the whole span shaped to — not per op, which §6.4 may
                // have cut the span into, and not per character.
                bool cjkSpan = CjkScripts.Includes(script.Script);
                bool spanUncovered = false;

                foreach (FontRun fontRun in fontRuns)
                {
                    if (fontRun.Glyphs.Count == 0)
                    {
                        // Nothing was drawn — HarfBuzz drops a default-ignorable a font has no
                        // invisible glyph for. An op with no glyphs paints nothing and carries no
                        // gid for FS-07 to map, so emitting one would put a line in every golden
                        // that says only that something was not drawn.
                        continue;
                    }

                    ShapedRun shaped = Emit(fontRun, run, placement, index, penPt);
                    ops.Add(shaped.Op);
                    shapedRuns.Add(shaped);

                    double advancePt = AdvanceOf(shaped.Op);
                    runAdvancesPt[index] += advancePt;
                    penPt += advancePt;
                    missing += MissingCharacters(shaped);
                    spanUncovered |= cjkSpan && HasPlaceholder(shaped.Op);
                }

                // spanUncovered can only have been set for a CJK span, so it needs no second guard.
                cjk = cjk.Merge(new CjkCoverage(cjkSpan, spanUncovered));
            }
        }

        return (new ShapedLine(ops, runAdvancesPt, runPlacements, penPt, missing, rightToLeft, shapedRuns), cjk);
    }

    /// <summary>
    /// FS-06 §6 step 6 for one shaped (script, font, style) run: turn HarfBuzz's design-unit output
    /// into an IR <c>text</c> op and its cluster map.
    /// </summary>
    /// <remarks>
    /// <paramref name="placement"/> rather than <paramref name="run"/> is what the geometry is built
    /// from — FS-06 §7's effective size and shifted baseline, which for a run §7 did not move are the
    /// run's own size and <c>0.0</c>. So there is one expression per field and no branch on
    /// <c>vertAlign</c> here at all; the branch is <see cref="VertAlignGeometry.PlacementOf(StyledRun)"/>'s, once
    /// per styled run.
    /// </remarks>
    private ShapedRun Emit(FontRun fontRun, StyledRun run, RunPlacement placement, int runIndex, double penPt)
    {
        ShapedGlyphs shaped = fontRun.Glyphs;
        double unitsPerEm = FontFor(fontRun.Font).UnitsPerEm;
        double sizePt = placement.EffectiveSizePt;

        double[]? pairs = fontRun.Plain is { } before && before.Count == shaped.Count ? new double[shaped.Count] : null;

        List<IrGlyph> glyphs = new(shaped.Count);
        for (int index = 0; index < shaped.Count; index++)
        {
            GlyphPosition position = shaped.Positions[index];
            if (pairs is not null)
            {
                pairs[index] = (position.XAdvance - fontRun.Plain!.Value.Positions[index].XAdvance) / unitsPerEm * sizePt;
            }

            // FS-06 §6.6's formula, written in its own order: hb_advance / upem × sizePt, and the
            // offsets likewise. Folding the two factors into one scale is not the same arithmetic —
            // floating-point multiplication is not associative — and the FS states the formula once,
            // the same reason FS-06 §4's MDW is written out longhand. The sizePt in it is FS-06 §7's
            // effective size, which is what "glyphs shaped at the reduced size" comes to when
            // HarfBuzz's own scale is the em square (ShapingFont).
            //
            // dy is negated because the two coordinate systems disagree about it and only about it:
            // HarfBuzz measures a glyph offset with +y UP, and the IR is +y DOWN (FS-00 §6). The
            // sign is applied to the design-unit integer so that a zero offset stays +0.
            glyphs.Add(new IrGlyph(
                (ushort)shaped.Infos[index].Codepoint,
                position.XAdvance / unitsPerEm * sizePt,
                position.XOffset / unitsPerEm * sizePt,
                -position.YOffset / unitsPerEm * sizePt));
        }

        var op = new IrTextOp(
            fontRun.Font.IrFontId,
            sizePt,
            run.Rgba,
            penPt,

            // The segment's own baseline, with FS-06 §7's shift off it. FS-03 adds the cell origin
            // and the baseline it computed; see ShapedLine for the convention and for who consumes
            // it.
            placement.YBaselinePt,

            // LTR for every run at M1 (FS-06 §6.5). §6.3's M1 rule renders right-to-left text in
            // logical order with dir = ltr, so a script that reads the other way is still ltr here
            // and the W5005 ReportBidi wrote for the cell is what says so.
            IrTextDirection.Ltr,
            fontRun.Text,
            glyphs);

        return new ShapedRun(runIndex, fontRun.Font, op, ClustersOf(shaped, fontRun.Text), pairs);
    }

    /// <summary>
    /// FS-06 §6 step 4 — font itemization: shape one script span, then split it wherever the font
    /// has to change and re-shape the parts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The unit is the cluster, and clusters exist only after shaping.</b> §6.4 says "walk
    /// clusters; a maximal contiguous cluster range not covered by the resolved font's cmap is
    /// re-resolved", so the span is shaped with the resolved font first and a cluster that came back
    /// as <c>.notdef</c> is the uncovered one. Asking the <c>cmap</c> character by character instead
    /// would answer a different question and answer it wrongly: Carlito's <c>cmap</c> has no
    /// U+0301 COMBINING ACUTE ACCENT, yet Carlito draws <c>e</c> + U+0301 perfectly well as a
    /// composed é — so a character-level walk sends the accent alone to another family and the
    /// reader gets one font's letter under another font's accent. The cluster is what a font either
    /// can or cannot draw, which is why the FS names it.
    /// </para>
    /// <para>
    /// <b>The <c>cmap</c> is still the oracle where §6.4 puts it</b> — on the other side of the
    /// question. Each maximal uncovered range is re-resolved once, through
    /// <c>FontResolver.ResolveScriptFallback</c>: a bundled family that covers all of it, else cluster by
    /// cluster in the fonts the user has given, and covering is that resolver's <c>cmap</c> query.
    /// </para>
    /// <para>
    /// <b>Ranges that end on the same face are merged.</b> "Each distinct font produces a separate
    /// shaping run" splits where the font changes, not where the question was asked — so a Han
    /// character in a Carlito run, whose chain runs out and comes back to Carlito, does not split
    /// its span into three. When nothing changes at all the first shaping is kept rather than
    /// repeated.
    /// </para>
    /// </remarks>
    private List<FontRun> ItemizeFonts(
        string text,
        ScriptSpan script,
        StyledRun run,
        ResolvedFont primary,
        ReportLocation location,
        bool report)
    {
        string spanText = text.Substring(script.Start, script.Length);
        bool? kerned = run.Kerned ?? ShapingFeatures.KernedOf(script.Script);
        ShapedGlyphs shaped = GlyphsOf(spanText, primary, script.Script, kerned);
        List<ShapedCluster> clusters = ClustersOf(shaped, spanText);

        List<CoverageRange> ranges = CoverageRanges(shaped, clusters, spanText);
        if (ranges.Count == 1 && !ranges[0].Uncovered)
        {
            return [new FontRun(spanText, primary, shaped)];
        }

        // One re-resolution per uncovered range, then a merge, so that a chain which lands back on
        // the resolved font leaves the span whole.
        List<(int End, ResolvedFont Font)> parts = [];
        int cluster = 0;
        foreach (CoverageRange range in ranges)
        {
            if (range.Uncovered)
            {
                List<int> starts = ClusterStarts(clusters, range, ref cluster);
                AddFallbacks(parts, spanText, starts, run.Font, location, report);
            }
            else
            {
                parts.Add((range.Start + range.Length, primary));
            }
        }

        List<FontRun> runs = [];
        int start = 0;
        for (int index = 0; index < parts.Count; index++)
        {
            (int end, ResolvedFont font) = parts[index];
            if (index < parts.Count - 1 && parts[index + 1].Font.IrFontId == font.IrFontId)
            {
                continue;
            }

            if (start == 0 && end == spanText.Length && font.IrFontId == primary.IrFontId)
            {
                // The whole span, on the font it was already shaped with: keep the first shaping
                // rather than repeating it.
                runs.Add(new FontRun(spanText, primary, shaped));
                break;
            }

            string runText = spanText[start..end];
            runs.Add(new FontRun(runText, font, GlyphsOf(runText, font, script.Script, kerned)));
            start = end;
        }

        return runs;
    }

    /// <summary>
    /// FS-06 §6 step 5: shapes each stretch of the run's own face that holds a sign once more, with its pairs
    /// kerned. A stretch goes on over a change of script and ends where the face changes.
    /// </summary>
    /// <param name="text">The run's filtered text.</param>
    /// <param name="spans">Its script spans in text order, whose shaping is replaced.</param>
    /// <param name="primary">The run's own face. A sign it has no glyph for kerns nothing.</param>
    /// <param name="signs">Where the signs stand in the text.</param>
    private void KernStretches(
        string text,
        List<(ScriptSpan Script, List<FontRun> Runs)> spans,
        ResolvedFont primary,
        IReadOnlyList<SignPlace> signs)
    {
        HashSet<int> ends = [.. signs.Select(static sign => sign.End)];
        List<(Script Script, List<FontRun> Runs, int Index, int Offset)> stretch = [];
        int start = 0;
        int end = 0;
        int next = 0;
        foreach ((ScriptSpan script, List<FontRun> runs) in spans)
        {
            for (int index = 0; index < runs.Count; index++)
            {
                int length = runs[index].Text.Length;
                if (runs[index].Font.IrFontId == primary.IrFontId)
                {
                    stretch.Add((script.Script, runs, index, end));
                }
                else
                {
                    KernStretch();
                    start = end + length;
                }

                end += length;
            }
        }

        KernStretch();

        void KernStretch()
        {
            // Both come in text order: the first held sign that is not before the stretch is in it, or none is.
            while (next < signs.Count && (signs[next].Start < start || !IsHeld(signs[next])))
            {
                next++;
            }

            if (next < signs.Count && signs[next].End <= end)
            {
                foreach ((Script script, List<FontRun> runs, int index, int offset) in stretch)
                {
                    if (ShapingFeatures.KernedOf(script) is not null)
                    {
                        FontRun run = runs[index];
                        runs[index] = run with { Glyphs = Kerned(run, script, offset, ends), Plain = run.Glyphs };
                    }
                }
            }

            stretch.Clear();
        }

        bool IsHeld(SignPlace sign) => sign.Start == sign.End || FontFor(primary).Holds(text[sign.Start]);
    }

    /// <summary>
    /// One run with its pairs kerned, but not a sign with what follows it, nor the blank after a sign with the
    /// letter after that (measured).
    /// </summary>
    /// <param name="run">The run as it is without.</param>
    /// <param name="script">Its script.</param>
    /// <param name="offset">Where it starts in the filtered text.</param>
    /// <param name="ends">Where the signs of that text end.</param>
    private ShapedGlyphs Kerned(FontRun run, Script script, int offset, HashSet<int> ends)
    {
        ShapedGlyphs kerned = GlyphsOf(run.Text, run.Font, script, kerned: true);

        // The two sets differ in the kerning alone, so glyph for glyph they are the same, unless a font hides
        // a substitution under that name.
        if (kerned.Count == run.Glyphs.Count)
        {
            for (int index = 0; index < kerned.Count - 1; index++)
            {
                int left = ClusterIndex(kerned.Infos[index].Cluster, run.Text.Length);
                int right = ClusterIndex(kerned.Infos[index + 1].Cluster, run.Text.Length);
                if (ends.Contains(offset + right) || (IsBlank(left) && ends.Contains(offset + left)))
                {
                    kerned.Positions[index].XAdvance = run.Glyphs.Positions[index].XAdvance;
                }
            }
        }

        return kerned;

        bool IsBlank(int at) => at < run.Text.Length && run.Text[at] == ' ';
    }

    /// <summary>Where each cluster of one range starts in the span, and at the end where the range ends.</summary>
    /// <param name="clusters">The span's clusters, in text order.</param>
    /// <param name="range">The range.</param>
    /// <param name="next">
    /// The first cluster that may lie in the range, and after the call in the next one. The ranges come in text
    /// order too, so a span is walked once however many ranges it has.
    /// </param>
    private static List<int> ClusterStarts(List<ShapedCluster> clusters, CoverageRange range, ref int next)
    {
        int end = range.Start + range.Length;
        List<int> starts = [range.Start];
        for (; next < clusters.Count && clusters[next].TextStart < end; next++)
        {
            if (clusters[next].TextStart > range.Start)
            {
                starts.Add(clusters[next].TextStart);
            }
        }

        starts.Add(end);
        return starts;
    }

    /// <summary>
    /// Re-resolves one uncovered range, and adds each font that draws a part of it with where that part
    /// ends in the span.
    /// </summary>
    private void AddFallbacks(
        List<(int End, ResolvedFont Font)> parts,
        string spanText,
        List<int> starts,
        FontKey requested,
        ReportLocation location,
        bool report)
    {
        List<IReadOnlyList<int>> characters = new(starts.Count - 1);
        for (int index = 0; index < starts.Count - 1; index++)
        {
            characters.Add(ScalarsOf(spanText, starts[index], starts[index + 1] - starts[index]));
        }

        int taken = 0;
        foreach (FontResolver.FallbackRun run in _fonts.ResolveScriptFallback(requested, characters, location, report))
        {
            taken += run.Clusters;
            parts.Add((starts[taken], run.Font));
        }
    }

    /// <summary>
    /// Groups a shaped span's clusters into maximal runs of the same coverage (FS-06 §6.4).
    /// </summary>
    /// <remarks>
    /// A cluster is uncovered when any of its glyphs is <c>.notdef</c>. Any, not all: a cluster that
    /// drew part of itself and gave up on the rest is a cluster this font cannot draw, and splitting
    /// inside it is not on the table — the cluster is the unit §6.4 walks.
    /// </remarks>
    private static List<CoverageRange> CoverageRanges(
        ShapedGlyphs shaped,
        List<ShapedCluster> clusters,
        string spanText)
    {
        if (clusters.Count == 0)
        {
            return [new CoverageRange(0, spanText.Length, Uncovered: false)];
        }

        List<CoverageRange> ranges = [];
        int start = 0;
        bool uncovered = IsUncovered(shaped, clusters[0]);

        foreach (ShapedCluster cluster in clusters)
        {
            bool clusterUncovered = IsUncovered(shaped, cluster);
            if (clusterUncovered == uncovered)
            {
                continue;
            }

            ranges.Add(new CoverageRange(start, cluster.TextStart - start, uncovered));
            start = cluster.TextStart;
            uncovered = clusterUncovered;
        }

        ranges.Add(new CoverageRange(start, spanText.Length - start, uncovered));
        return ranges;
    }

    private static bool IsUncovered(ShapedGlyphs shaped, ShapedCluster cluster)
    {
        for (int glyph = cluster.FirstGlyph; glyph < cluster.FirstGlyph + cluster.GlyphCount; glyph++)
        {
            if (shaped.Infos[glyph].Codepoint == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The code points of one uncovered cluster — what a font has to cover to draw it.</summary>
    private static List<int> ScalarsOf(string spanText, int start, int length) =>
        [.. ScriptItemizer.Scalars(spanText, start, length).Select(static scalar => scalar.Value)];

    /// <summary>
    /// The cluster map FS-06 §6.6 retains: which characters each group of glyphs came from.
    /// </summary>
    /// <remarks>
    /// HarfBuzz's cluster values are the UTF-16 indices this run was fed, and
    /// <c>MonotoneCharacters</c> makes them non-decreasing — so a group of glyphs sharing a value
    /// spans from that value to the next distinct one, and the last group runs to the end of the
    /// run. The clamps guard a field HarfBuzz owns rather than a case this code can reach: an
    /// out-of-range cluster would otherwise surface as an exception from <c>Substring</c> in
    /// whichever consumer read the map, a long way from here.
    /// </remarks>
    private static List<ShapedCluster> ClustersOf(ShapedGlyphs shaped, string runText)
    {
        List<ShapedCluster> clusters = [];
        int index = 0;

        while (index < shaped.Count)
        {
            uint cluster = shaped.Infos[index].Cluster;
            int end = index + 1;
            while (end < shaped.Count && shaped.Infos[end].Cluster == cluster)
            {
                end++;
            }

            int start = ClusterIndex(cluster, runText.Length);
            int next = end < shaped.Count
                ? Math.Max(start, ClusterIndex(shaped.Infos[end].Cluster, runText.Length))
                : runText.Length;

            clusters.Add(new ShapedCluster(start, next - start, index, end - index));
            index = end;
        }

        return clusters;
    }

    /// <summary>One HarfBuzz cluster value as an index into the run's text, bounded by it.</summary>
    private static int ClusterIndex(uint cluster, int length) =>
        cluster >= (uint)length ? length : (int)cluster;

    /// <summary>
    /// How many characters of one shaped run ended as <c>.notdef</c> (FS-06 §6.7).
    /// </summary>
    /// <remarks>
    /// Counted through the cluster map rather than by counting glyph 0s, because W5004's message
    /// says "character(s)" and a cluster is the group of characters one placeholder stands for. A
    /// character outside the BMP is one character, not two.
    /// </remarks>
    private static int MissingCharacters(ShapedRun run)
    {
        int missing = 0;
        foreach (ShapedCluster cluster in run.Clusters)
        {
            bool placeholder = false;
            for (int glyph = cluster.FirstGlyph; glyph < cluster.FirstGlyph + cluster.GlyphCount; glyph++)
            {
                placeholder |= run.Op.Glyphs[glyph].Gid == 0;
            }

            if (placeholder)
            {
                missing += ScriptItemizer.Scalars(run.Text, cluster.TextStart, cluster.TextLength).Count;
            }
        }

        return missing;
    }

    /// <summary>
    /// Whether one emitted op drew a <c>.notdef</c> — FS-06 §10's "no resolved font covers".
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read off the emitted glyphs rather than off the <c>cmap</c>, for the reason §6.4 walks
    /// clusters: a placeholder in the output is the only evidence that the whole chain — the
    /// resolved font, the bundled families, the fonts the user has given — had nothing to
    /// draw with. By the time this is asked the hops have already happened, so a gid 0 here is
    /// final.
    /// </para>
    /// <para>
    /// <b>Any glyph, and so any part of the run.</b> A span half of whose characters came back as
    /// placeholders is a span the available fonts did not cover, and §10's "runs that no resolved font
    /// covers" is said of the run and not of its half. The alternative reading — fire only when the whole
    /// run is undrawable — would leave a mostly-broken cell silently unflagged, which FS-00 §3 R2
    /// does not allow.
    /// </para>
    /// </remarks>
    /// <param name="op">The emitted op.</param>
    /// <returns><see langword="true"/> if any glyph is gid 0.</returns>
    private static bool HasPlaceholder(IrTextOp op)
    {
        foreach (IrGlyph glyph in op.Glyphs)
        {
            if (glyph.Gid == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The advance width of one emitted run, in points — FS-06 §8's <c>wRun</c> per run.</summary>
    private static double AdvanceOf(IrTextOp op)
    {
        double advancePt = 0.0;
        foreach (IrGlyph glyph in op.Glyphs)
        {
            advancePt += glyph.AdvPt;
        }

        return advancePt;
    }

    /// <summary>One stretch in one face, as HarfBuzz shapes it; the only call of it, and counted.</summary>
    private ShapedGlyphs GlyphsOf(string text, ResolvedFont font, Script script, bool? kerned)
    {
        Count(text.Length);
        return FontFor(font).Shape(text, script, kerned: kerned);
    }

    /// <summary>The open HarfBuzz face behind one <c>IrFontId</c>, opening it on first use.</summary>
    private ShapingFont FontFor(ResolvedFont font)
    {
        if (_shapingFonts.TryGetValue(font.IrFontId, out ShapingFont? opened))
        {
            return opened;
        }

        opened = ShapingFont.Open(font.FontBytes);
        _shapingFonts.Add(font.IrFontId, opened);
        return opened;
    }

    /// <summary>
    /// The FS-06 §5 metrics of one <c>IrFontId</c>, read on first use.
    /// </summary>
    /// <remarks>
    /// Cached for the reason <see cref="FontFor"/> is, and it matters more here: reading metrics
    /// parses the whole font file, and FS-06 §9 needs an <c>Ascent</c> and a line height for every
    /// stacked cell — so a sheet of rotated cells would otherwise re-parse one face per cell. The
    /// record is immutable and the read is a pure function of the font's bytes, so a cached one and
    /// a fresh one are the same answer (FS-00 §3 R4).
    /// </remarks>
    private FontMetrics MetricsFor(ResolvedFont font)
    {
        if (_metrics.TryGetValue(font.IrFontId, out FontMetrics? read))
        {
            return read;
        }

        read = FontMeasurement.ReadMetrics(font);
        _metrics.Add(font.IrFontId, read);
        return read;
    }

    /// <summary>
    /// <see cref="ShapeVertical"/>'s boundary check — the same three questions
    /// <see cref="Validate"/> asks of a styled run, plus FS-06 §9's own two inputs.
    /// </summary>
    /// <remarks>
    /// The origin is checked for the reason the size is: a non-finite coordinate is not caught by
    /// anything downstream — it is added to every baseline and every x — and the IR validator would
    /// then report a non-finite value from a stage that had already returned successfully.
    /// </remarks>
    /// <param name="font">The family and style requested.</param>
    /// <param name="sizePt">The em size in points.</param>
    /// <param name="origin">FS-06 §9's stack top and stack axis.</param>
    private static void ValidateVertical(FontKey font, double sizePt, VerticalStackOrigin origin)
    {
        if (string.IsNullOrWhiteSpace(font.Family))
        {
            throw new ArgumentException("A vertical stack's font request carries no family name.", nameof(font));
        }

        if (!double.IsFinite(sizePt) || sizePt <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizePt),
                sizePt,
                "A vertical stack's font size must be a finite number greater than zero.");
        }

        if (!double.IsFinite(origin.StackTopPt) || !double.IsFinite(origin.AxisXPt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(origin),
                origin,
                "A vertical stack's top and axis must both be finite numbers (FS-06 §9).");
        }
    }

    /// <summary>
    /// The public boundary's argument check. <see cref="StyledRun"/> validates none of its members,
    /// for the reason <see cref="FontKey"/> does not: the record is the shape FS-06 §6 declares, and
    /// this is the call that owns what a usable one is.
    /// </summary>
    private static void Validate(IReadOnlyList<IReadOnlyList<StyledRun>> segments)
    {
        foreach (IReadOnlyList<StyledRun> segment in segments)
        {
            ArgumentNullException.ThrowIfNull(segment);
            foreach (StyledRun run in segment)
            {
                ArgumentNullException.ThrowIfNull(run);

                if (run.Text is null)
                {
                    throw new ArgumentException("A styled run carries no text.", nameof(segments));
                }

                if (run.Font is null)
                {
                    throw new ArgumentException("A styled run carries no font request.", nameof(segments));
                }

                if (string.IsNullOrWhiteSpace(run.Font.Family))
                {
                    throw new ArgumentException("A styled run's font request carries no family name.", nameof(segments));
                }

                // IsFinite first: NaN is neither negative nor zero, so ThrowIfNegativeOrZero waves
                // it through and every advance the run produced would be NaN — which the IR
                // validator then reports as a non-finite value from a stage that had already
                // returned. Same guard, and the same reason, as FS-06 §4's MeasureMaxDigitWidthPx.
                if (!double.IsFinite(run.SizePt) || run.SizePt <= 0.0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(segments),
                        run.SizePt,
                        "A styled run's font size must be a finite number greater than zero.");
                }

                // Here rather than where FS-06 §7 reads it, because this call runs before anything
                // has been shaped or recorded: an undefined value caught inside the loop over
                // segments would already have put ops in one list and a feature occurrence in the
                // report for the segments before it, and a partial report is worse than a refusal
                // (FS-00 §10). VertAlignGeometry.PlacementOf refuses it too, for an internal caller
                // that has no boundary of its own.
                if (!Enum.IsDefined(run.VertAlign))
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(segments),
                        run.VertAlign,
                        "A styled run's vertAlign must be one of the three ST_VerticalAlignRun values (FS-01 §5).");
                }
            }
        }
    }

    /// <summary>
    /// One maximal stretch of a script span drawn with a single face, already shaped (FS-06 §6.4).
    /// </summary>
    /// <param name="Text">The stretch's own text — what IR <c>text.unicode</c> carries.</param>
    /// <param name="Font">The face it was shaped with.</param>
    /// <param name="Glyphs">What that face made of it.</param>
    /// <param name="Plain">The same before a sign kerned it (FS-06 §6 step 5); <see langword="null"/> where none did.</param>
    private readonly record struct FontRun(string Text, ResolvedFont Font, ShapedGlyphs Glyphs, ShapedGlyphs? Plain = null);

    /// <summary>
    /// One maximal stretch of a shaped span whose clusters agree about whether the font drew them
    /// (FS-06 §6.4).
    /// </summary>
    /// <param name="Start">Index of the first code unit, into the script span's own text.</param>
    /// <param name="Length">Length in code units.</param>
    /// <param name="Uncovered">Whether the clusters in it came back as <c>.notdef</c>.</param>
    private readonly record struct CoverageRange(int Start, int Length, bool Uncovered);

    /// <summary>
    /// What FS-06 §10's detection saw in one stretch of text — a span, a segment, or a whole cell.
    /// </summary>
    /// <remarks>
    /// Two flags rather than one, because §10 has two outcomes and they are not each other's
    /// negation: a cell with no CJK in it at all reports nothing, while a cell whose CJK was drawn
    /// reports the faithful entry. The default value is "no CJK seen", which is what an empty cell
    /// merges to.
    /// </remarks>
    /// <param name="Present">Whether any span carried one of <see cref="CjkScripts.All"/>.</param>
    /// <param name="Uncovered">Whether any such span ended with a <c>.notdef</c> in it.</param>
    private readonly record struct CjkCoverage(bool Present, bool Uncovered)
    {
        /// <summary>Both flags of two stretches, or-ed — so the deviation wins over the faithful case.</summary>
        /// <param name="other">The other stretch.</param>
        /// <returns>The union.</returns>
        internal CjkCoverage Merge(CjkCoverage other) =>
            new(Present || other.Present, Uncovered || other.Uncovered);
    }
}
