using System.Globalization;
using SkiaSharp;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §1 step 2's platform font set, read through SkiaSharp's font manager.
/// </summary>
/// <remarks>
/// <para>
/// Nothing here runs unless <c>--use-system-fonts</c> was passed and the sandbox allows it: the
/// resolver checks both before it asks a source for anything, so the default conversion never
/// touches the platform's font configuration at all. That is what FS-06 §1 step 2's default-off
/// decision buys — the same input and options give the same output on every machine.
/// </para>
/// <para>
/// The handles are (family, style index) pairs, and each one re-opens its face when read. Holding
/// the typefaces open instead would keep a native handle per installed face alive for the whole
/// conversion, for a set the conversion will use at most a handful of.
/// </para>
/// </remarks>
public sealed class SkiaSystemFontSource : ISystemFontSource
{
    /// <summary>
    /// Separates a handle name's family from its style index. A character no font family contains,
    /// so the two halves of a handle name can always be told apart by eye in a diagnostic.
    /// </summary>
    private const char IndexSeparator = '#';

    /// <summary>The shared instance. The font manager behind it is Skia's own process-wide one.</summary>
    public static SkiaSystemFontSource Instance { get; } = new();

    private SkiaSystemFontSource()
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Every face of every family the platform reports, in the platform's own order — the resolver
    /// sorts them, so this method does not have to.
    /// </remarks>
    public IReadOnlyList<FontFileHandle> Enumerate()
    {
        // Not disposed: SKFontManager.Default is Skia's process-wide manager, and this type never
        // owns it.
        SKFontManager manager = SKFontManager.Default;

        List<FontFileHandle> handles = [];
        foreach (string family in manager.GetFontFamilies())
        {
            using SKFontStyleSet styles = manager.GetFontStyles(family);
            for (int index = 0; index < styles.Count; index++)
            {
                // Copied out of the loop variable: a `for` declares one variable for the whole
                // loop, so every closure would otherwise share it and read the final value.
                int face = index;
                handles.Add(new FontFileHandle(
                    family + IndexSeparator + index.ToString(CultureInfo.InvariantCulture),
                    () => Read(family, face)));
            }
        }

        return handles;
    }

    /// <summary>
    /// Reads one face of one family out of the platform's font set.
    /// </summary>
    /// <remarks>
    /// A face the platform lists but will not open — a stale font-cache entry, a file whose
    /// permissions changed since the cache was built — comes back as no bytes, and the resolver
    /// skips it. FS-06 gives step 2 no warning code of its own, and W5007 says "in fonts directory"
    /// in so many words, so reporting a platform face through it would tell the user about a
    /// directory they did not name. A face nobody requested is not an approximation of anything;
    /// one that was requested falls through to step 3 and is reported there.
    /// </remarks>
    /// <param name="family">The family name the platform reported.</param>
    /// <param name="index">The face's index within that family's style set.</param>
    /// <returns>
    /// The complete font file, or an empty array when the face cannot be opened. For a face that is in a
    /// collection, that one face as a file of its own: the platform lists each of them by itself, and the
    /// whole collection would be all of them once for each.
    /// </returns>
    private static byte[] Read(string family, int index)
    {
        using SKFontStyleSet styles = SKFontManager.Default.GetFontStyles(family);
        using SKTypeface? typeface = styles.CreateTypeface(index);
        if (typeface is null)
        {
            return [];
        }

        using SKStreamAsset? stream = typeface.OpenStream(out int member);
        if (stream is not { HasLength: true, Length: > 0 })
        {
            return [];
        }

        byte[] bytes = new byte[stream.Length];
        if (stream.Read(bytes, bytes.Length) != bytes.Length)
        {
            return [];
        }

        // The number's upper half is FreeType's, for an instance of a variable font.
        return SfntCollection.IsCollection(bytes) ? SfntCollection.Font(bytes, member & 0xFFFF) : bytes;
    }
}
