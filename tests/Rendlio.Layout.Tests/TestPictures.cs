using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>Picture sources for the tests of frames that hold no picture.</summary>
internal static class TestPictures
{
    /// <summary>
    /// No admitted part, no theme and no governor: a frame that asked for a picture's bytes would be
    /// told it has none, and one that had to decode would fail loudly.
    /// </summary>
    internal static PictureSources None => new(
        new ImageTable(new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)),
        new SvgPictureTranslations(theme: null, governor: null, SvgLimits.Defaults),
        Governor: null);
}
