using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// The rasters that were asked for last, as many as a number of pixels has room for, so that the logo on every sheet
/// and the texture of six hundred shapes are read once.
/// </summary>
/// <param name="most">
/// The most pixels it holds. One raster with more is held as the only one: a background that every sheet has is large.
/// </param>
internal sealed class RasterMemory(long most)
{
    private readonly Dictionary<string, LinkedListNode<(string Name, DecodedImage Raster)>> _held = new(StringComparer.OrdinalIgnoreCase);

    // The one that was asked for longest ago comes first.
    private readonly LinkedList<(string Name, DecodedImage Raster)> _order = new();

    private long _pixels;

    /// <summary>A raster that is still held.</summary>
    /// <param name="name">What it was kept as.</param>
    /// <returns>The raster, or null.</returns>
    internal DecodedImage? Find(string name)
    {
        if (!_held.TryGetValue(name, out LinkedListNode<(string Name, DecodedImage Raster)>? node))
        {
            return null;
        }

        _order.Remove(node);
        _order.AddLast(node);
        return node.Value.Raster;
    }

    /// <summary>Lets go of what has no room beside a raster that is about to be made.</summary>
    /// <param name="pixels">How many pixels that one has.</param>
    internal void MakeRoom(long pixels)
    {
        while (_order.First is { } oldest && _pixels + pixels > most)
        {
            _order.RemoveFirst();
            _held.Remove(oldest.Value.Name);
            _pixels -= Pixels(oldest.Value.Raster);
        }
    }

    /// <summary>Keeps a raster that is not held.</summary>
    /// <param name="name">What it is asked for by.</param>
    /// <param name="raster">The raster, which nothing writes over any more.</param>
    internal void Keep(string name, DecodedImage raster)
    {
        MakeRoom(Pixels(raster));
        _held.Add(name, _order.AddLast((name, raster)));
        _pixels += Pixels(raster);
    }

    private static long Pixels(DecodedImage raster) => (long)raster.Width * raster.Height;
}
