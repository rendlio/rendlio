using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// A stretch of a run's glyphs, and what it stands for where its codes do not say so (FS-07 §4,
/// <c>ActualText</c>).
/// </summary>
/// <remarks>
/// A glyph has one <c>ToUnicode</c> entry in a whole document, so a character without a glyph, or a letter
/// that shares its glyph with another spelling, cannot be copied from the codes. Only the stretch that is
/// wrong states its text. When the whole run did, MuPDF wrote the letters around the wrong one twice.
/// </remarks>
/// <param name="First">Its first glyph.</param>
/// <param name="End">The glyph after its last.</param>
/// <param name="Stated">Its text, or <see langword="null"/> when a reader gets it from the codes.</param>
/// <param name="Silent">
/// Whether nothing with ink is shown in it, so that it needs a glyph nobody sees, if the font has one
/// (<see cref="PdfEmbeddedFont.SilentGid"/>): readers hang <c>/ActualText</c> on shown glyphs, and pdfium
/// only on those with ink.
/// </param>
internal readonly record struct PdfTextPiece(int First, int End, string? Stated, bool Silent)
{
    /// <summary>Cuts a run into its pieces, in order and without a gap.</summary>
    /// <param name="run">The run; it has at least one glyph.</param>
    /// <param name="font">Its embedded font.</param>
    /// <param name="notdefIsDrawn">Whether gid 0 is drawn as a path (FS-07 §7 row 5) and has no code.</param>
    /// <returns>The pieces. One, with nothing stated, for an ordinary run.</returns>
    internal static IReadOnlyList<PdfTextPiece> Of(IrTextOp run, PdfEmbeddedFont font, bool notdefIsDrawn) =>
        OfOneCharacterEach(run, font, notdefIsDrawn) ?? OfOneStretch(run, font, notdefIsDrawn);

    /// <summary>
    /// The usual case: every glyph without an entry stands for one character, as gid 0 does (FS-06 §6.5's
    /// clusters), and all others are spelled. <see langword="null"/> when that does not come out.
    /// </summary>
    private static List<PdfTextPiece>? OfOneCharacterEach(IrTextOp run, PdfEmbeddedFont font, bool notdefIsDrawn)
    {
        List<PdfTextPiece> pieces = [];
        string text = run.Unicode;
        int first = 0;
        int start = 0;
        int at = 0;
        bool stated = false;

        for (int index = 0; index < run.Glyphs.Count; index++)
        {
            ushort gid = run.Glyphs[index].Gid;
            string? spelled = Spelled(font, gid, notdefIsDrawn);
            if (spelled is null && gid != PdfEmbeddedFont.NotdefGid)
            {
                // The second glyph of a cluster. The first one has the whole of its text.
                continue;
            }

            bool missing = spelled is null;
            if (missing != stated)
            {
                Close(index);
                stated = missing;
            }

            if (missing)
            {
                if (at == text.Length)
                {
                    return null;
                }

                at += char.IsSurrogatePair(text, at) ? 2 : 1;
            }
            else if (Stands(spelled!, text, at))
            {
                at += spelled!.Length;
            }
            else
            {
                return null;
            }
        }

        if (at != text.Length)
        {
            return null;
        }

        Close(run.Glyphs.Count);
        return pieces;

        void Close(int end)
        {
            if (end > first)
            {
                pieces.Add(stated
                    ? new PdfTextPiece(first, end, text[start..at], !ShowsInk(run, font, notdefIsDrawn, first, end))
                    : new PdfTextPiece(first, end, null, Silent: false));
            }

            first = end;
            start = at;
        }
    }

    /// <summary>
    /// The rest: what is spelled at the beginning and at the end of the run stays as it is, and everything
    /// between states its text in one piece.
    /// </summary>
    private static List<PdfTextPiece> OfOneStretch(IrTextOp run, PdfEmbeddedFont font, bool notdefIsDrawn)
    {
        string text = run.Unicode;
        int first = 0;
        int start = 0;
        while (first < run.Glyphs.Count
            && SpelledOrSecond(first) is { } spelled
            && Stands(spelled, text, start))
        {
            start += spelled.Length;
            first++;
        }

        int end = run.Glyphs.Count;
        int stop = text.Length;
        while (end > first
            && SpelledOrSecond(end - 1) is { } spelled
            && stop - spelled.Length >= start
            && Stands(spelled, text, stop - spelled.Length))
        {
            stop -= spelled.Length;
            end--;
        }

        // A no-break space that shares the glyph of the space has nothing a reader could hang its text on.
        // It takes the letter beside it along.
        while ((start == stop || !(ShowsInk(run, font, notdefIsDrawn, first, end) || HasNotdef(first, end)))
            && (first > 0 || end < run.Glyphs.Count))
        {
            if (end < run.Glyphs.Count)
            {
                stop += SpelledOrSecond(end)!.Length;
                end++;
            }
            else
            {
                first--;
                start -= SpelledOrSecond(first)!.Length;
            }
        }

        List<PdfTextPiece> pieces = [];
        if (first > 0)
        {
            pieces.Add(new PdfTextPiece(0, first, null, Silent: false));
        }

        pieces.Add(new PdfTextPiece(first, end, text[start..stop], !ShowsInk(run, font, notdefIsDrawn, first, end)));
        if (end < run.Glyphs.Count)
        {
            pieces.Add(new PdfTextPiece(end, run.Glyphs.Count, null, Silent: false));
        }

        return pieces;

        string? SpelledOrSecond(int index) =>
            Spelled(font, run.Glyphs[index].Gid, notdefIsDrawn)
            ?? (run.Glyphs[index].Gid == PdfEmbeddedFont.NotdefGid ? null : "");

        bool HasNotdef(int from, int to)
        {
            for (int index = from; index < to; index++)
            {
                if (run.Glyphs[index].Gid == PdfEmbeddedFont.NotdefGid)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static string? Spelled(PdfEmbeddedFont font, ushort gid, bool notdefIsDrawn) =>
        notdefIsDrawn && gid == PdfEmbeddedFont.NotdefGid ? null : font.GidToUnicode.GetValueOrDefault(gid);

    private static bool Stands(string spelled, string text, int at) =>
        string.CompareOrdinal(text, at, spelled, 0, spelled.Length) == 0;

    private static bool ShowsInk(IrTextOp run, PdfEmbeddedFont font, bool notdefIsDrawn, int first, int end)
    {
        for (int index = first; index < end; index++)
        {
            ushort gid = run.Glyphs[index].Gid;
            if (!(notdefIsDrawn && gid == PdfEmbeddedFont.NotdefGid) && font.HasInk(gid))
            {
                return true;
            }
        }

        return false;
    }
}
