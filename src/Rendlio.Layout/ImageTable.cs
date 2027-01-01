using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-08 §3's <c>images[]</c> for one document: the payloads layer 7's picture arm reaches, each
/// given a dense 0-based id at the moment an <c>image</c> op first names it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order of first <em>use</em>, and use means an op.</b> §3 states the ids as "dense, 0-based,
/// assigned in order of first use", and the use is the <c>image</c> op that names one — so an id is
/// handed out by <see cref="Use"/>, which the plan calls while it emits a page, and never by the
/// plan that decided a picture would be drawn. A picture planned on a sheet and then held by no
/// page (anchored outside the print area, say) therefore puts nothing in the table, and the table
/// carries no payload an op does not name. Pages are emitted in document order and a page's frames
/// in drawing-part order, so the numbering is a function of the document and of nothing else — no
/// dictionary's enumeration order reaches it: the dictionary is consulted, never walked.
/// </para>
/// <para>
/// <b>One entry per media part, however many frames embed it.</b> Two pictures of one logo are two
/// ops over one entry — the relationship FS-01 §2.1 draws between a frame and a part, and the one
/// <see cref="WorkbookModel.Media"/> is keyed by. Parts are compared as that table compares them,
/// ordinal and case-insensitive.
/// </para>
/// <para>
/// <b>An edited picture is an entry of its own</b> (RE-1887): the pixels a crop leaves, or a mirror's.
/// The part itself is then here only if some other picture draws it whole, which is what keeps the
/// pixels an author cropped away out of the document.
/// </para>
/// <para>
/// <b>The digest is computed once per entry</b>, when the entry is made — FS-08 §3's <c>sha256</c>,
/// lowercase hex over exactly the bytes the entry carries, which for a picture drawn as it is stored
/// are the part's own. Spelled through
/// <see cref="Convert.ToHexString(byte[])"/> rather than <c>ToHexStringLower</c>, which arrived in
/// .NET 9 and this library still ships a <c>net8.0</c> leg.
/// </para>
/// <para>
/// One per <see cref="LayoutEngine.Layout"/> call, and not thread-safe: a conversion lays its pages
/// out on one thread, in order, which is what makes first use well defined at all.
/// </para>
/// </remarks>
internal sealed class ImageTable
{
    private readonly Dictionary<string, int> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _digests = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IrImage> _images = [];

    /// <summary>Starts an empty table over a workbook's admitted media.</summary>
    /// <param name="media">
    /// <see cref="WorkbookModel.Media"/>: the payloads FS-01 §2.1's images module admitted, by part
    /// name. A frame whose part is not here has no bytes layer 7 can draw.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="media"/> is <see langword="null"/>.</exception>
    internal ImageTable(IReadOnlyDictionary<string, MediaImage> media)
    {
        ArgumentNullException.ThrowIfNull(media);
        Media = media;
    }

    /// <summary>The admitted media this table draws from.</summary>
    internal IReadOnlyDictionary<string, MediaImage> Media { get; }

    /// <summary>The edited payloads this document's pictures share: one per part and edit.</summary>
    internal PictureEdits Edits { get; } = new();

    /// <summary>What the frames of this document were painted as whose pixels were made here, for the next one like them.</summary>
    internal Dictionary<FrameLook, ImmutableArray<ShapePaintOp>> Looks { get; } = [];

    /// <summary>The entries so far, in id order.</summary>
    internal IReadOnlyList<IrImage> Images => _images;

    /// <summary>
    /// The id an <c>image</c> op names for a payload — the existing one, or the next dense id if no
    /// op has named it yet.
    /// </summary>
    /// <param name="image">The payload, as <see cref="Media"/> holds it.</param>
    /// <returns>The payload's id in <c>images[]</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The payload is not one of the two codecs FS-08 §3's <c>images[]</c> carries — an <c>svg</c>
    /// payload, which FS-01 §2.1.1 translates to path ops and never draws as an <c>image</c>.
    /// </exception>
    internal int Use(MediaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        // The media table holds SVG parts beside the rasters since RE-1254, and an entry here is an
        // IrImage a back-end decodes: IrValidator refuses any codec but these two at document level,
        // far from the op that named it. So the refusal is here, at the one door into images[].
        if (!IsRaster(image))
        {
            throw new ArgumentException(
                $"Media part '{image.PartName}' has codec '{image.Codec}', which images[] does not carry (FS-08 §3).",
                nameof(image));
        }

        if (_ids.TryGetValue(image.PartName, out int id))
        {
            return id;
        }

        id = _images.Count;
        _images.Add(new IrImage(id, image.Codec, DigestOf(image), Whole(image.Bytes)));
        _ids.Add(image.PartName, id);
        return id;
    }

    /// <summary>The SHA-256 of a payload, in lowercase hex: what two parts share that hold one picture.</summary>
    /// <param name="image">The payload, as <see cref="Media"/> holds it.</param>
    /// <returns>The digest, worked out once for a part.</returns>
    internal string DigestOf(MediaImage image)
    {
        if (!_digests.TryGetValue(image.PartName, out string? digest))
        {
            _digests[image.PartName] = digest = Convert.ToHexString(SHA256.HashData(image.Bytes.Span)).ToLowerInvariant();
        }

        return digest;
    }

    /// <summary>
    /// A payload as the array it is stored in: nothing writes to one, and a report full of photographs is
    /// the largest thing in the process, so it is not held twice.
    /// </summary>
    private static byte[] Whole(ReadOnlyMemory<byte> bytes) =>
        MemoryMarshal.TryGetArray(bytes, out ArraySegment<byte> segment)
        && segment.Array is { } array
        && segment.Count == array.Length
            ? array
            : bytes.ToArray();

    /// <summary>
    /// Whether a payload is one an <c>image</c> op can draw: a JPEG or a PNG, the two codecs FS-08
    /// §3's <c>images[]</c> carries — not an <c>svg</c> part.
    /// </summary>
    /// <param name="image">A payload from <see cref="Media"/>.</param>
    /// <returns><see langword="true"/> for <c>jpeg</c> and <c>png</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    internal static bool IsRaster(MediaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return image.Codec is "jpeg" or "png";
    }
}
