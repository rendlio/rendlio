using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// One of FS-07 §5's shared <c>ExtGState</c> objects: a name, the alpha it carries, and the
/// dictionary a document layer writes for it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two entries, because §5 names two.</b> The object is <c>{ca: a/255, CA: a/255}</c> — the
/// nonstroking and stroking constant alphas of ISO 32000-1 §11.6.4.4 — and nothing else. In
/// particular there is no <c>/BM</c>: §5 says blend mode is always Normal, <c>/Normal</c> is the
/// value ISO 32000-1 Table 58 gives <c>BM</c> when it is absent, and §7 row 8's acceptance is that
/// the emitter has <em>no code paths</em> for what it does not do. Writing the default explicitly
/// would put a byte in every one of these dictionaries that no clause of FS-07 asks for, and would
/// give a golden a spelling to disagree about. <c>/Type /ExtGState</c> is absent for the same
/// reason and on the same authority — Table 58 makes it optional.
/// </para>
/// <para>
/// <b>The dictionary text is here rather than in the document layer</b> because the content stream
/// and the resource object have to agree about one alpha. The layer that writes the indirect
/// object — <c>PdfSharpEmitter.BeginDoc</c>, PdfSharp's under ADR-001 §A.7 — consumes
/// <see cref="Name"/> as the key of every page's <c>/Resources /ExtGState</c> entry and
/// <see cref="AlphaConstant"/> as the text of both operands, written as PDF literals so no second
/// formatter stands between this record and the file; it composes neither. <see cref="DictionaryText"/>
/// is the same object in one line — the spelling <c>expected.extgstates.txt</c> pins — and the file
/// carries the same tokens with PdfSharp's white space between them, which
/// <c>Fs07ObjectOrderTests</c> reads back token for token.
/// </para>
/// </remarks>
/// <param name="Name">The PDF name object, <c>/GS1</c> … <c>/GSn</c> — with the solidus, because that is what both the <c>gs</c> operand and the resource dictionary key are.</param>
/// <param name="Alpha">
/// The alpha channel this state carries. 255 is the state that gives full opacity back, and a document has
/// it only when it needs it (FS-07 §5).
/// </param>
internal sealed record PdfExtGState(string Name, byte Alpha)
{
    /// <summary>The <c>ca</c>/<c>CA</c> operand text: <c>a / 255</c> at four decimals (FS-07 §5).</summary>
    internal string AlphaConstant => PdfOperands.AlphaConstant(Alpha);

    /// <summary>The whole dictionary, e.g. <c>&lt;&lt; /ca 0.5020 /CA 0.5020 &gt;&gt;</c>.</summary>
    /// <remarks>
    /// <c>ca</c> and <c>CA</c> take the same operand from the same call, so a fill and a stroke of
    /// one colour cannot end up differently translucent — §5 states one value for both.
    /// </remarks>
    internal string DictionaryText
    {
        get
        {
            string constant = AlphaConstant;
            return "<< /ca " + constant + " /CA " + constant + " >>";
        }
    }
}

/// <summary>
/// Every <c>ExtGState</c> one document needs, named per FS-07 §5 — the first of the two passes an
/// alpha-bearing emission takes over a <see cref="DocumentIr"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a pass, and why it cannot be the emitter's.</b> §5 assigns names "in ascending alpha
/// order" across the <em>document</em>, so the name of the first translucent op a page carries
/// depends on alphas that may only appear on a later page. <see cref="IPdfEmitter"/> (FS-07 §1) is
/// handed one op at a time and never sees the document, and by the time playback reaches page two
/// page one's content stream is already written — so the collection has to complete before any
/// stream is serialised. <see cref="IrPlayback.Play"/> is deliberately not where it goes either:
/// FS-07 §1 defines that driver as one emitter call per IR op, and a document-wide analysis inside
/// it would be a second thing it does. So: <see cref="Collect"/> first, then play, with the emitter
/// holding the table. An emitter implementation is constructed with one and hands it to each page's
/// <see cref="PdfContentWriter"/>.
/// </para>
/// <para>
/// <b>Internal, like the operator writer and the number formatter.</b> The surface this assembly
/// publishes is <see cref="IPdfEmitter"/> and the types it names (FS-07 §1, ADR-001 "the engine
/// targets the interface"); a resource table is machinery behind it, and
/// <c>Fs07EmitterContractTests.The_assembly_publishes_the_seam_and_nothing_behind_it</c> is the
/// census that keeps it that way. The PdfSharp adapter that consumes this,
/// <c>PdfSharpEmitter</c>, is inside this assembly and is constructed over the
/// <see cref="DocumentIr"/> it collects from, so nothing outside the assembly needs the type.
/// </para>
/// </remarks>
internal sealed class PdfExtGStateTable
{
    /// <summary>
    /// Full opacity, where every content stream starts. It gets an <c>ExtGState</c> and a <c>gs</c> only
    /// where an op paints with it after a translucent one in the same scope (FS-07 §5).
    /// </summary>
    internal const byte Opaque = 0xFF;

    /// <summary>The name prefix FS-07 §5 spells: <c>/GS1</c> … <c>/GSn</c>.</summary>
    private const string NamePrefix = "/GS";

    /// <summary>Alpha → name, for the <c>gs</c> operand every translucent paint op writes.</summary>
    private readonly Dictionary<byte, string> _names;

    private PdfExtGStateTable(IReadOnlyList<PdfExtGState> states)
    {
        States = states;
        _names = states.ToDictionary(state => state.Alpha, state => state.Name);
    }

    /// <summary>
    /// The table of a document that paints nothing translucent — what <see cref="Collect"/> returns
    /// for one, and a legitimate value rather than a default: a page whose every colour is opaque
    /// needs no <c>ExtGState</c> at all.
    /// </summary>
    internal static PdfExtGStateTable Empty { get; } = new([]);

    /// <summary>The states, ascending by <see cref="PdfExtGState.Alpha"/> — which is name order.</summary>
    internal IReadOnlyList<PdfExtGState> States { get; }

    /// <summary>
    /// Collects one <c>ExtGState</c> per distinct alpha &lt; 255 the document paints with, and one for 255
    /// where an opaque op follows a translucent one in its scope, named <c>/GS1</c> … <c>/GSn</c> in
    /// ascending alpha order (FS-07 §5).
    /// </summary>
    /// <param name="document">The whole display list — every page, because §5's order is document-wide.</param>
    /// <returns>The table; <see cref="Empty"/>'s contents when nothing translucent is painted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document carries an op outside IR 1.0, so whether it paints is unknown. Same arm, same
    /// reason and same FS-08 §3.1 rule as <see cref="IrPlayback"/>'s.
    /// </exception>
    internal static PdfExtGStateTable Collect(DocumentIr document)
    {
        ArgumentNullException.ThrowIfNull(document);

        HashSet<byte> distinct = [];
        foreach (IrPage page in document.Pages)
        {
            // What PdfContentWriter.EstablishAlpha will find: q copies the state, Q gives it back.
            Stack<byte> outer = new();
            byte established = Opaque;
            foreach (IrOp op in page.Ops)
            {
                switch (op)
                {
                    case IrSaveOp:
                        outer.Push(established);
                        break;

                    case IrRestoreOp:
                        // An unbalanced restore is IrValidator's to report, and the writer's to refuse.
                        established = outer.TryPop(out byte before) ? before : Opaque;
                        break;

                    case IrClipRectOp:
                        break;

                    default:
                        byte alpha = AlphaOf(op);
                        if (alpha != Opaque || established != Opaque)
                        {
                            distinct.Add(alpha);
                        }

                        established = alpha;
                        break;
                }
            }
        }

        List<PdfExtGState> states = new(distinct.Count);

        // Why: ascending alpha, NOT first-use order. FS-07 §5 states the order and calls it
        // deterministic, and FS-07 §8.3 gives the ExtGStates a fixed slot in the object traversal
        // order — so the name a state gets decides an object number, and naming them as they are
        // first met would make that number a function of paint sequence. Two documents with the
        // same colours in a different z-order would then differ in bytes, which FS-00 §3 R4
        // forbids. First-use order is the obvious implementation and it is the wrong one.
        foreach (byte alpha in distinct.Order())
        {
            string name = NamePrefix + (states.Count + 1).ToString(CultureInfo.InvariantCulture);
            states.Add(new PdfExtGState(name, alpha));
        }

        return new PdfExtGStateTable(states);
    }

    /// <summary>The <c>gs</c> operand that establishes one alpha.</summary>
    /// <param name="alpha">The paint op's alpha channel.</param>
    /// <returns>The <c>ExtGState</c> name.</returns>
    /// <exception cref="InvalidOperationException">
    /// This table has no state for the alpha, which means the op being painted was not in the document
    /// <see cref="Collect"/> walked. Emitting no <c>gs</c> instead would paint the op at the alpha
    /// before it — the silent approximation FS-00 §10 forbids — and naming an object that was never
    /// written would produce a PDF no viewer can render.
    /// </exception>
    internal string NameFor(byte alpha)
    {
        if (_names.TryGetValue(alpha, out string? name))
        {
            return name;
        }

        string alphaText = alpha.ToString(CultureInfo.InvariantCulture);
        string held = States.Count.ToString(CultureInfo.InvariantCulture);

        throw new InvalidOperationException(
            $"No ExtGState was collected for alpha {alphaText}, so FS-07 §4's 'gs' cannot be "
            + $"written for it. This table holds {held} state(s); FS-07 §5 collects them over the "
            + "whole document, so the page being emitted belongs to a document other than the one "
            + "PdfExtGStateTable.Collect walked.");
    }

    /// <summary>
    /// The alpha channel one op paints with, or <see cref="Opaque"/> for an op that paints no colour
    /// of its own.
    /// </summary>
    /// <remarks>
    /// The four colourless arms are spelled out rather than swept into the default, so the default
    /// keeps the meaning it has in <see cref="IrPlayback"/>: an op outside FS-08 §3.1's frozen nine.
    /// <c>image</c> is one of them deliberately — an image's transparency is an <c>SMask</c> (FS-07
    /// §6 row 4, which §7 row 9 admits under PDF/A-2b), not a colour this table could take an alpha
    /// from. The reachable guard against a tenth colour-bearing op is
    /// <c>PdfExtGStateTableTests.Collect_reads_the_alpha_of_every_colour_bearing_op_of_the_closed_hierarchy</c>,
    /// which counts the hierarchy by reflection.
    /// </remarks>
    /// <param name="op">The op to read.</param>
    /// <returns>Its alpha channel.</returns>
    private static byte AlphaOf(IrOp op) => op switch
    {
        // A tile's two colours carry their alphas in the picture's own soft mask (PdfTile).
        IrFillRectOp { Tile: not null } or IrFillPathOp { Tile: not null } => Opaque,
        IrFillRectOp fillRect => Alpha(fillRect.Rgba),
        IrLineOp line => Alpha(line.Rgba),
        IrFillPathOp fillPath => Alpha(fillPath.Rgba),
        IrStrokePathOp strokePath => Alpha(strokePath.Rgba),
        IrTextOp text => Alpha(text.Rgba),
        IrSaveOp or IrRestoreOp or IrClipRectOp or IrImageOp => Opaque,
        _ => throw new InvalidOperationException(
            $"IR op '{op.Op}' ({op.GetType().Name}) is outside the frozen nine of FS-08 §3.1, so "
            + "whether it paints a colour — and with what alpha — is undefined. A document reaching "
            + "here has come from a producer this build does not know."),
    };

    /// <summary>The alpha channel of an 0xRRGGBBAA colour (FS-08 §4).</summary>
    /// <param name="rgba">The colour.</param>
    /// <returns>Its low byte.</returns>
    private static byte Alpha(uint rgba) => (byte)(rgba & 0xFFu);
}
