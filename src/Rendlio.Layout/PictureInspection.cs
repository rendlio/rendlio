using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// What a diagnose keeps of the workbook's pictures from one sheet to the next: which of them decode, and
/// what each SVG part became. One object for the run, as <see cref="NumberFormatInspection"/> is, because
/// a broken part is reported once however many sheets show it (FS-03 §14.1), exactly as a conversion does.
/// </summary>
public sealed class PictureInspection
{
    private PictureInspection(PictureSources sources, ResolvedTheme? theme)
    {
        Sources = sources;
        Theme = theme;
    }

    /// <summary>What <see cref="DrawingLayer.Classify"/> reads pictures from.</summary>
    internal PictureSources Sources { get; }

    /// <summary>The workbook's theme, or <see langword="null"/>: a header's colour may be one of its own (§11.1).</summary>
    internal ResolvedTheme? Theme { get; }

    /// <summary>Starts an inspection.</summary>
    /// <param name="media">The admitted payloads: <see cref="WorkbookModel.Media"/>.</param>
    /// <param name="theme">
    /// The workbook's resolved theme, or <see langword="null"/>: an SVG picture's theme hooks resolve
    /// against it exactly as a conversion's do (FS-01 §2.1.1).
    /// </param>
    /// <param name="governor">
    /// The run's governor, which an SVG part and a picture that has to be edited are read under (FS-12 §4,
    /// §11) — required as soon as a sheet shows one, and <see langword="null"/> is otherwise accepted.
    /// </param>
    /// <returns>The inspection, to be handed to <see cref="DrawingLayer.Classify"/> with every sheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="media"/> is <see langword="null"/>.</exception>
    public static PictureInspection Create(
        IReadOnlyDictionary<string, MediaImage> media,
        ResolvedTheme? theme = null,
        ResourceGovernor? governor = null)
    {
        ArgumentNullException.ThrowIfNull(media);

        return new PictureInspection(new PictureSources(
            new ImageTable(media, draws: false),
            new SvgPictureTranslations(theme, governor, SvgLimits.Defaults),
            governor), theme);
    }
}
