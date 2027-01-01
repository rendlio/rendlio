using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §11.5: what the codes of a header or footer that lead outside the string stand for, namely a theme
/// colour, a theme font and a picture. Asked once for a string of a sheet, so what is said about them is said once.
/// </summary>
/// <param name="sources">The run's images, and the governor a picture is decoded under.</param>
/// <param name="theme">The workbook's theme (FS-01 §6.7.3), or <see langword="null"/> when the host has none.</param>
/// <param name="report">The run accumulator.</param>
internal sealed class HeaderFooterResolution(PictureSources sources, ResolvedTheme? theme, ReportBuilder report)
{
    /// <summary>The detail beside an <c>F-LAY-hf</c> <c>approximated</c> occurrence for a theme colour the workbook does not hold.</summary>
    internal const string ThemeColorMissingDetail =
        "A header or footer states a theme colour (&K04-024) that the workbook's theme does not have, or states "
        + "in a form that is not read, so its text is black.";

    /// <summary>The detail beside an <c>F-LAY-hf-picture</c> <c>rendered</c> occurrence.</summary>
    internal const string RenderedDetail =
        "The picture of the header or footer (&G) is drawn at its size, on every page that has it.";

    /// <summary>The detail beside an <c>F-LAY-hf-picture</c> <c>approximated</c> occurrence.</summary>
    internal const string ConstructDetail =
        "The picture of the header or footer (&G) is drawn without what W3023 names.";

    /// <summary>The detail beside an <c>F-LAY-hf-picture</c> <c>skipped</c> occurrence.</summary>
    internal const string AbsentDetail =
        "A &G stands in a header or footer whose section has no picture, or one that shows no pixel of its "
        + "source. Excel prints nothing for it either.";

    /// <summary>The detail beside an <c>F-LAY-hf-picture</c> <c>unsupported</c> occurrence; W3008 says why.</summary>
    internal const string LostDetail =
        "The picture of a header or footer (&G) is not drawn, and its room in the line stays empty.";

    /// <summary>§11.1 rule 3: the family that stands for the theme's body typeface, and the one for its heading typeface.</summary>
    private const string BodyFamily = "-";
    private const string HeadingFamily = "+";

    private const string Linked = "it is a link to a file outside the workbook";
    private const string Unread = "the workbook does not hold it, or the part that names it cannot be read";

    /// <summary>The box a picture is laid in: one by one, so that the plan's rectangle is in fractions of the picture's own.</summary>
    private static readonly PictureBox UnitBox = PictureBox.Of(new IrRect(0.0, 0.0, 1.0, 1.0), null, ShapeTransform.Identity);

    /// <summary>Resolves one string's tokens.</summary>
    /// <param name="sheet">The sheet the string belongs to.</param>
    /// <param name="variant">Which of the sheet's strings it is.</param>
    /// <param name="footer">Whether it is the footer.</param>
    /// <param name="tokens">Its tokens, as the tokenizer gave them.</param>
    /// <returns>
    /// The tokens with every theme colour as a colour, every theme font by its name, the first <c>&amp;G</c> of a
    /// section as its picture and every other one gone.
    /// </returns>
    internal TokenizedHeaderFooter Resolve(Sheet sheet, HeaderFooterVariant variant, bool footer, TokenizedHeaderFooter tokens)
    {
        var where = ReportLocation.ForSheet(sheet.Name);
        return tokens with
        {
            Left = Section(HeaderFooterSection.Left),
            Center = Section(HeaderFooterSection.Center),
            Right = Section(HeaderFooterSection.Right),
        };

        IReadOnlyList<HeaderFooterToken> Section(HeaderFooterSection section)
        {
            List<HeaderFooterToken> resolved = [];
            bool pictured = false;
            foreach (HeaderFooterToken token in tokens.Of(section))
            {
                switch (token)
                {
                    case HeaderFooterThemeColorToken themed:
                        resolved.Add(new HeaderFooterColorToken(Color(themed, where)));
                        break;

                    case HeaderFooterFontToken { Family: BodyFamily } font:
                        resolved.Add(font with { Family = theme?.MinorLatinTypeface, OfTheme = true });
                        break;

                    case HeaderFooterFontToken { Family: HeadingFamily } font:
                        resolved.Add(font with { Family = theme?.MajorLatinTypeface, OfTheme = true });
                        break;

                    case HeaderFooterFieldToken { Field: HeaderFooterField.Picture }:
                        if (!pictured && Picture(sheet, PlaceOf(section, footer, variant), where) is { } picture)
                        {
                            resolved.Add(picture);
                        }

                        pictured = true;
                        break;

                    default:
                        resolved.Add(token);
                        break;
                }
            }

            return resolved;
        }
    }

    /// <summary>The id the VML part gives the picture of a section: <c>LH</c>, <c>CFEVEN</c>.</summary>
    internal static string PlaceOf(HeaderFooterSection section, bool footer, HeaderFooterVariant variant) =>
        string.Concat(
            section switch
            {
                HeaderFooterSection.Left => "L",
                HeaderFooterSection.Right => "R",
                _ => "C",
            },
            footer ? "F" : "H",
            variant switch
            {
                HeaderFooterVariant.Even => "EVEN",
                HeaderFooterVariant.First => "FIRST",
                _ => string.Empty,
            });

    private Rgba Color(HeaderFooterThemeColorToken themed, ReportLocation where)
    {
        ResolvedColor resolved = ColorResolver.Resolve(
            new ColorAttributes(
                Auto: null,
                Rgb: null,
                themed.Theme.ToString(CultureInfo.InvariantCulture),
                (themed.TintPercent / 100.0).ToString(CultureInfo.InvariantCulture),
                Indexed: null),
            ColorContext.TextOrBorder,
            theme,
            IndexedPalette.Default);
        if (!resolved.IsFaithful)
        {
            report.Add(Features.F_LAY_Hf, FeatureStatus.Approximated, where, ThemeColorMissingDetail);
        }

        return resolved.Color;
    }

    private HeaderFooterPictureToken? Picture(Sheet sheet, string place, ReportLocation sheetWhere)
    {
        if (sheet.HeaderPictures.FirstOrDefault(one => one.Place == place) is not { } picture)
        {
            report.Add(Features.F_LAY_HfPicture, FeatureStatus.Skipped, sheetWhere, AbsentDetail);
            return null;
        }

        return new HeaderFooterPictureToken(picture, Plan(picture, sheet.InBlackAndWhite, ReportLocation.ForObject(sheet.Name, place)));
    }

    /// <summary>What is drawn for a picture, and the entry it owes; <see langword="null"/> when nothing is.</summary>
    private PictureFramePlan? Plan(HeaderFooterPicture picture, bool isGrey, ReportLocation where)
    {
        if (picture.Source is PictureSource.Linked or PictureSource.Dangling)
        {
            return Lost(picture.Source == PictureSource.Linked ? Linked : Unread, where);
        }

        PictureCrop? crop = PictureFramePainter.Cropped(picture.Crop);
        MediaImage? image = PictureFramePainter.Payload(picture.Source, picture.ImagePartName, sources);
        if (picture.Source == PictureSource.None || (image is not null && crop is { } cut && !PictureWindow.LeavesAPixel(cut, image)))
        {
            report.Add(Features.F_LAY_HfPicture, FeatureStatus.Skipped, where, AbsentDetail);
            return null;
        }

        if (image is null
            || PictureFramePainter.Lay(UnitBox, crop, picture.Constructs?.Recolour, isGrey, image, sources, report) is not { } plan)
        {
            return Lost($"'{picture.ImagePartName}' is a kind of image that is not drawn, or it cannot be read", where);
        }

        if (picture.Constructs is { Elements: { Count: > 0 } unread })
        {
            report.Add(Features.F_LAY_HfPicture, FeatureStatus.Approximated, where, ConstructDetail);
            report.Warn(
                LayoutWarnings.PictureConstructNotApplied,
                LayoutWarnings.Severity(LayoutWarnings.PictureConstructNotApplied),
                [picture.Place, string.Join(", ", unread)],
                where);
        }
        else
        {
            report.Add(Features.F_LAY_HfPicture, FeatureStatus.Rendered, where, RenderedDetail);
        }

        return plan;
    }

    private PictureFramePlan? Lost(string reason, ReportLocation where)
    {
        report.Warn(
            LayoutWarnings.HeaderFooterPictureNotRendered,
            LayoutWarnings.Severity(LayoutWarnings.HeaderFooterPictureNotRendered),
            [reason],
            where);
        report.Add(Features.F_LAY_HfPicture, FeatureStatus.Unsupported, where, LostDetail);
        return null;
    }
}
