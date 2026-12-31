namespace Rendlio.Layout;

/// <summary>Which of a sheet's three header/footer pairs FS-03 §11.3 selects for a page.</summary>
internal enum HeaderFooterVariant
{
    /// <summary><c>oddHeader</c>/<c>oddFooter</c> — also the pair that serves every page when <c>differentOddEven</c> is clear.</summary>
    Odd,

    /// <summary><c>evenHeader</c>/<c>evenFooter</c> — every second paper of the print under <c>differentOddEven</c>.</summary>
    Even,

    /// <summary><c>firstHeader</c>/<c>firstFooter</c> — the first paper of the print under <c>differentFirst</c>.</summary>
    First,
}

/// <summary>
/// FS-03 §11.3: the document-wide logical page numbering, and the per-page choice between a sheet's
/// three header/footer pairs.
/// </summary>
/// <remarks>
/// <para>
/// <b>Logical numbers run across the whole print job.</b> "Logical page numbers run 1..N across the
/// whole print job (all printed sheets, in output order). A sheet with <c>useFirstPageNumber=1</c>
/// restarts the counter at its <c>firstPageNumber</c> for its first page; subsequent sheets continue
/// from wherever the counter is." So the counter is one value threaded through every printed sheet
/// in FS-10's selection order, and only a sheet that asks moves it. A sheet that prints no pages
/// neither reads nor moves it — there is no first page to restart at.
/// </para>
/// <para>
/// <b>Which header a page takes goes by its place in the print</b>, and never by the number printed on
/// it or by its place in its sheet: a sheet that begins on the second paper begins with its even header,
/// whatever its <c>firstPageNumber</c> says, and the first header stands on the first paper of the print
/// alone. <c>&amp;N</c> is the physical total and is not this type's — it is a sum the caller already has.
/// </para>
/// </remarks>
internal static class HeaderFooterVariants
{
    /// <summary>§11.3's logical page numbers for every page of every sheet, in emission order.</summary>
    /// <param name="sheets">The paginated sheets, in the order their pages are emitted.</param>
    /// <returns>One list per sheet, index-aligned with <paramref name="sheets"/>, holding one number per page of that sheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheets"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<IReadOnlyList<int>> LogicalNumbers(IReadOnlyList<SheetPages> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);

        // A long, so that a firstPageNumber near int.MaxValue followed by more pages clamps rather
        // than wraps; the stored number is what &P prints, and a wrapped one would be a negative
        // page number no sheet asked for.
        long counter = 1;
        List<IReadOnlyList<int>> numbers = new(sheets.Count);
        foreach (SheetPages sheet in sheets)
        {
            int count = sheet.PageCount;
            if (count > 0 && sheet.Setup is { UseFirstPageNumber: true } setup)
            {
                counter = setup.FirstPageNumber;
            }

            int[] pages = new int[count];
            for (int index = 0; index < count; index++)
            {
                pages[index] = (int)Math.Clamp(counter, int.MinValue, int.MaxValue);
                counter++;
            }

            numbers.Add(pages);
        }

        return numbers;
    }

    /// <summary>§11.3's selection for one page.</summary>
    /// <param name="spec">The sheet's header/footer facts.</param>
    /// <param name="place">The page's 1-based place among all the pages of the print.</param>
    /// <returns>The variant.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="place"/> is below 1.</exception>
    internal static HeaderFooterVariant Select(HeaderFooterSpec spec, int place)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentOutOfRangeException.ThrowIfLessThan(place, 1);

        // Both by the paper's place in the whole print, as Excel has it (FS-03 §11.3): the first sheet
        // that prints owns the first paper, so no other sheet's differentFirst ever has a page.
        if (place == 1 && spec.DifferentFirst)
        {
            return HeaderFooterVariant.First;
        }

        if (spec.DifferentOddEven)
        {
            return place % 2 == 0 ? HeaderFooterVariant.Even : HeaderFooterVariant.Odd;
        }

        return HeaderFooterVariant.Odd;
    }

    /// <summary>The header string a variant names. Empty is §11.3's "no header".</summary>
    /// <param name="spec">The sheet's header/footer facts.</param>
    /// <param name="variant">The variant.</param>
    /// <returns>The raw string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not one of the three.</exception>
    internal static string Header(HeaderFooterSpec spec, HeaderFooterVariant variant)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return variant switch
        {
            HeaderFooterVariant.Odd => spec.OddHeader,
            HeaderFooterVariant.Even => spec.EvenHeader,
            HeaderFooterVariant.First => spec.FirstHeader,
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Not one of FS-03 §11.3's three variants."),
        };
    }

    /// <summary>The footer string a variant names. Empty is §11.3's "no footer".</summary>
    /// <param name="spec">The sheet's header/footer facts.</param>
    /// <param name="variant">The variant.</param>
    /// <returns>The raw string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not one of the three.</exception>
    internal static string Footer(HeaderFooterSpec spec, HeaderFooterVariant variant)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return variant switch
        {
            HeaderFooterVariant.Odd => spec.OddFooter,
            HeaderFooterVariant.Even => spec.EvenFooter,
            HeaderFooterVariant.First => spec.FirstFooter,
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Not one of FS-03 §11.3's three variants."),
        };
    }
}
