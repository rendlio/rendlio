using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// Plays a <see cref="DocumentIr"/> into an <see cref="IPdfEmitter"/> — FS-07 §1's playback rules
/// as executable code, and the only code in the engine that drives the emitter seam.
/// </summary>
/// <remarks>
/// <para>
/// The rules, verbatim: <c>EmbedFont</c> for every <c>fonts[]</c> entry in array order, then
/// <c>RegisterImage</c> for <c>images[]</c> in array order, then pages in order; within a page, one
/// emitter call per IR op in array order, then one per link. Paint order <em>is</em> array order
/// (FS-08 §3, §5).
/// </para>
/// <para>
/// <b>What this deliberately does not do.</b> No clipping, no culling, no reordering, no coalescing
/// of adjacent ops, no state tracking: the emitter performs those or does not, and every op the
/// document carries reaches it in the position the document put it in. An op whose geometry lies
/// entirely outside the page box is still played. This matters more than it looks — FS-08 §5's
/// z-order contract is a statement about array order, so a driver that reordered anything would
/// invalidate every golden in <c>spec/fixtures/IR/</c> without changing one of them.
/// </para>
/// <para>
/// <b>The op switch is exhaustive by construction.</b> <c>IrOp</c> is a closed hierarchy — an
/// <see langword="abstract"/> record with a <see langword="private protected"/> constructor — so
/// IR 1.0's nine sealed records are the only ops that exist, and FS-08 §2 rule 4 freezes the table.
/// The compiler cannot prove that from outside <c>Rendlio.Ir</c>, so the switch keeps a final arm
/// that throws, which is also FS-08 §3.1's stated rule for an emitter meeting an op it does not
/// know: fail fast, exit 5. The reachable guard against a tenth op is
/// <c>IrPlaybackTests.Play_calls_the_emitter_once_for_every_op_of_the_closed_hierarchy</c>, which
/// counts the hierarchy by reflection.
/// </para>
/// </remarks>
public static class IrPlayback
{
    /// <summary>How many ops of a page are played between two looks at the run's limits.</summary>
    private const int CheckpointInterval = 1_000;

    /// <summary>
    /// Plays one document into one emitter, exactly once, in FS-07 §1's order:
    /// <c>BeginDoc</c> · <c>EmbedFont</c>* · <c>RegisterImage</c>* ·
    /// (<c>BeginPage</c> · ops · <c>Link</c>* · <c>EndPage</c>)* · <c>EndDoc</c>.
    /// </summary>
    /// <param name="document">The display list to play.</param>
    /// <param name="emitter">The emitter to play it into. Its lifetime belongs to the caller; this method never disposes it.</param>
    /// <param name="meta">
    /// Document metadata for <see cref="IPdfEmitter.BeginDoc"/>. It is a parameter rather than a
    /// projection of <c>document.Meta</c> because FS-07 §8 and §9 decide it from the input bytes and
    /// the options, which the IR does not carry, and because <c>IrMeta.Title</c>'s
    /// <see langword="null"/> means "derive from the filename" where <see cref="PdfDocMeta.Title"/>'s
    /// means "omit".
    /// </param>
    /// <param name="profile">The conformance profile for <see cref="IPdfEmitter.BeginDoc"/>.</param>
    /// <param name="fonts">
    /// The per-font payloads FS-06 produced, keyed by <c>IrFont.Id</c>. Every font the document
    /// declares must have one; see <see cref="PdfFontPayload"/> for why the payload is injected
    /// rather than read from <c>Rendlio.Text</c>. Images need no equivalent — <c>IrImage</c> already
    /// carries its codec and bytes.
    /// </param>
    /// <param name="checkpoint">
    /// Called before each page and every so many ops of one, so that a host can end a long document by
    /// throwing (FS-12 §6), or <see langword="null"/>.
    /// </param>
    /// <returns>The bytes <see cref="IPdfEmitter.EndDoc"/> returned.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// A font the document declares has no payload in <paramref name="fonts"/>, or the document
    /// carries an op outside IR 1.0. Both are engine bugs and reach the user as exit 5 (FS-00 §10).
    /// </exception>
    public static byte[] Play(
        DocumentIr document,
        IPdfEmitter emitter,
        PdfDocMeta meta,
        PdfProfile profile,
        IReadOnlyDictionary<int, PdfFontPayload> fonts,
        Action? checkpoint = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(fonts);

        // FS-08 §3's IrMeta.Deterministic is what "this document was produced in deterministic
        // mode" means, and FS-00 §3 R1 makes the IR the only thing an emitter sees — so taking the
        // bit from a second parameter would create two answers to one question and leave the IR
        // field with no consumer at all.
        emitter.BeginDoc(meta, profile, document.Meta.Deterministic);

        foreach (IrFont font in document.Fonts)
        {
            PdfFontPayload payload = PayloadFor(fonts, font);
            emitter.EmbedFont(
                font,
                payload.SubsetBytes,
                payload.SubsetTag,
                payload.UsedGids,
                payload.GidToUnicode,
                payload.GidToAdvance,
                payload.UnitsPerEm,
                payload.GlyphCount,
                payload.Synthetic,
                payload.Descriptor);
        }

        foreach (IrImage image in document.Images)
        {
            emitter.RegisterImage(image);
        }

        foreach (IrPage page in document.Pages)
        {
            checkpoint?.Invoke();
            emitter.BeginPage(page.WidthPt, page.HeightPt);

            int played = 0;
            foreach (IrOp op in page.Ops)
            {
                PlayOp(emitter, op);
                if (++played % CheckpointInterval == 0)
                {
                    checkpoint?.Invoke();
                }
            }

            foreach (IrLink link in page.Links ?? [])
            {
                emitter.Link(link);
            }

            emitter.EndPage();
        }

        return emitter.EndDoc();
    }

    /// <summary>One emitter call for one op — the FS-08 §3.1 table, row by row and in its order.</summary>
    /// <param name="emitter">The emitter to call.</param>
    /// <param name="op">The op to play.</param>
    private static void PlayOp(IPdfEmitter emitter, IrOp op)
    {
        switch (op)
        {
            case IrSaveOp:
                emitter.Save();
                break;

            case IrRestoreOp:
                emitter.Restore();
                break;

            case IrClipRectOp clipRect:
                emitter.ClipRect(clipRect.Rect);
                break;

            case IrFillRectOp fillRect:
                emitter.FillRect(fillRect.Rect, fillRect.Rgba, fillRect.Tile);
                break;

            case IrLineOp line:
                emitter.Line(line.X1, line.Y1, line.X2, line.Y2, line.Rgba, line.WidthPt, line.Dash);
                break;

            case IrFillPathOp fillPath:
                emitter.FillPath(fillPath.Path, fillPath.Rgba, fillPath.FillRule, fillPath.Tile);
                break;

            case IrStrokePathOp strokePath:
                emitter.StrokePath(
                    strokePath.Path,
                    strokePath.Rgba,
                    strokePath.WidthPt,
                    strokePath.Dash,
                    strokePath.Cap,
                    strokePath.Join);
                break;

            case IrTextOp text:
                emitter.TextRun(text);
                break;

            case IrImageOp image:
                emitter.Image(image.ImageId, image.Rect);
                break;

            default:
                // Unreachable while IR 1.0 is frozen; FS-08 §3.1's rule for the day it is not.
                throw new InvalidOperationException(
                    $"IR op '{op.Op}' ({op.GetType().Name}) is outside the frozen nine of FS-08 "
                    + "§3.1, so no emitter call is defined for it. A document reaching here has "
                    + "come from a producer this build does not know.");
        }
    }

    /// <summary>Looks up one font's payload, refusing the gap rather than embedding nothing.</summary>
    /// <param name="fonts">The payloads the caller wired.</param>
    /// <param name="font">The font the document declares.</param>
    /// <returns>The payload for <paramref name="font"/>.</returns>
    private static PdfFontPayload PayloadFor(IReadOnlyDictionary<int, PdfFontPayload> fonts, IrFont font)
    {
        if (fonts.TryGetValue(font.Id, out PdfFontPayload? payload))
        {
            return payload;
        }

        // Skipping the font instead would produce a PDF whose text ops reference a font resource
        // that was never written — FS-07 §7 row 4 requires every font embedded, in both profiles.
        throw new InvalidOperationException(
            $"No subset payload was supplied for IR font {font.Id} ({font.Family}, weight "
            + $"{font.Weight}{(font.Italic ? ", italic" : string.Empty)}). FS-07 §1 embeds every "
            + "fonts[] entry before any page, and FS-06 §11.6 produces one payload per font.");
    }
}
