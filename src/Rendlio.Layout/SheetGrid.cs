namespace Rendlio.Layout;

/// <summary>
/// One column's resolved physical width (FS-03 §13; produced by §2.4).
/// </summary>
/// <remarks>
/// The width is already through the whole of §2: the file's character units have been turned into
/// whole 96-dpi pixels by §2.2's <c>px(w)</c> and then into points by <c>pt = px * 0.75</c>. Nothing
/// downstream re-derives it, and nothing downstream sees the stored <c>col/@width</c> — which is the
/// point of the type: MDW arithmetic happens once, in one place, per sheet.
/// </remarks>
/// <param name="Index">
/// The column's 1-based number, as §2.4 counts them (<c>A</c> is 1). Present rather than implied by
/// list position because a <see cref="SheetGrid"/> may describe a print area rather than the whole
/// sheet, and pagination (§6.3) reports column numbers to the report and to §6.2's break maths.
/// </param>
/// <param name="WidthPt">
/// The width in points. <b>Zero when <paramref name="Hidden"/> is set</b> — §2.4 step 2 resolves a
/// hidden or <c>width="0"</c> column to 0 pt, and §6.3 step 1 paginates over hidden columns because
/// they "simply add 0". Never negative.
/// </param>
/// <param name="Hidden">
/// Whether §2.4 step 2 hid the column, from <c>@hidden="1"</c> or <c>@width="0"</c>. Carried beside
/// a zero width rather than inferred from it, because the two facts are reported differently:
/// <c>F-LAY-col-hidden</c> is an occurrence, a legitimately zero-width column is not. §2.4's closing
/// paragraph is why <c>@collapsed</c> never reaches here — Excel writes <c>hidden="1"</c> on the
/// members of a collapsed group and <c>@collapsed</c> only marks the summary column, which hides
/// nothing.
/// </param>
public sealed record ColMetric(int Index, double WidthPt, bool Hidden);

/// <summary>
/// One row's resolved physical height (FS-03 §13; produced by §3).
/// </summary>
/// <param name="Index">The row's 1-based number, as §3 counts them.</param>
/// <param name="HeightPt">
/// The height in points — the unit the file itself stores rows in (§3.1), so no conversion has
/// happened, only precedence and the §3.2 auto-height maximum. <b>Zero when
/// <paramref name="Hidden"/> is set</b> (§3.1's <c>row/@hidden="1"</c>, §3.3). Never negative.
/// </param>
/// <param name="Hidden">
/// Whether the row resolved to zero height — <c>row/@hidden="1"</c>, or
/// <c>sheetFormatPr/@zeroHeight="1"</c> with no explicit <c>row</c> entry (§3.1). §3.3 states what
/// follows: it stays in the range, contributes nothing to pagination budgets, paints nothing, and
/// its cells neither spill nor receive spill.
/// </param>
/// <param name="AutoGrown">
/// Whether §3.2 grew the row above its base height. This is the fact the report needs to grade
/// <c>F-LAY-row-auto</c>, and it is not recoverable from <paramref name="HeightPt"/>: a row whose
/// computed need happens to equal its stored <c>@ht</c> is indistinguishable from one that was never
/// a candidate. §3.1's precedence rules mean it is always <see langword="false"/> for a row with
/// <c>@customHeight="1"</c> ("use it exactly, never auto-grow or shrink"), and §3.2 only ever grows
/// — never shrinks below the base.
/// </param>
public sealed record RowMetric(int Index, double HeightPt, bool Hidden, bool AutoGrown);

/// <summary>
/// One sheet's resolved grid — the output of FS-03 §2 and §3, and the input every later section
/// measures against (FS-03 §13).
/// </summary>
/// <remarks>
/// <para>
/// This is where §2's and §3's arithmetic stops. Cumulative offsets — §14's <c>colX</c>/<c>rowY</c>
/// for drawing anchors, and the cell rectangles §8.1 lays content into — are prefix sums over
/// <see cref="Cols"/> and <see cref="Rows"/> in index order, and are computed by the children that
/// need them rather than cached here: a stored offset is a second encoding of the same fact, free to
/// disagree with the widths it was derived from.
/// </para>
/// <para>
/// <b>Order is part of the contract.</b> <see cref="Cols"/> is left→right and <see cref="Rows"/> is
/// top→bottom, both ascending by <c>Index</c> and both including the hidden entries at zero extent
/// (§6.3 step 1 paginates over them). FS-00 §3 R4 makes the IR a pure function of (model, options),
/// and §12's row-major emission order is defined over these two lists, so an unordered grid would
/// make the IR depend on enumeration order.
/// </para>
/// <para>
/// Record equality compares <see cref="Cols"/> and <see cref="Rows"/> by <em>reference</em>, as it
/// does for every collection member of a C# record — the same caveat <c>DocumentIr</c> carries
/// (FS-08 §6: compare documents by their canonical JSON, never by record equality). Two grids built
/// from the same sheet are equal only if they share their lists.
/// </para>
/// </remarks>
/// <param name="Cols">Every column of the grid, left→right, ascending by index, hidden ones included.</param>
/// <param name="Rows">Every row of the grid, top→bottom, ascending by index, hidden ones included.</param>
/// <param name="DefaultColWidthPt">
/// The sheet's default column width in points (§2.3) — the width <see cref="Cols"/> entries with no
/// <c>cols/col</c> match already carry, kept because a column outside the grid's own range still has
/// one and because it is what §2.3's two branches produced.
/// </param>
/// <param name="DefaultRowHeightPt">
/// The sheet's default row height in points (§3.1) — <c>sheetFormatPr/@defaultRowHeight</c>, or
/// §3.2's single-line auto height when <c>sheetFormatPr</c> is absent entirely.
/// </param>
/// <param name="MdwPx">
/// The Maximum Digit Width of the Normal style's font, in whole pixels at 96 dpi (§2.1). Every width
/// above was computed from it, and it is carried so the report and the fixtures can say which
/// calibration was in force: §2.1 warns that GDI-versus-HarfBuzz hinting can shift it by ±1 px,
/// which shifts every column, and that is what OPEN-1 exists to settle.
/// </param>
public sealed record SheetGrid(
    IReadOnlyList<ColMetric> Cols,
    IReadOnlyList<RowMetric> Rows,
    double DefaultColWidthPt,
    double DefaultRowHeightPt,
    int MdwPx);
