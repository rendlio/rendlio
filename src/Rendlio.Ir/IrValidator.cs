namespace Rendlio.Ir;

/// <summary>
/// Checks a <see cref="DocumentIr"/> against the FS-08 §7 contract. It runs in debug builds, in
/// tests and behind <c>--emit-ir</c>: producers are expected to emit valid IR, so every finding is
/// an engine bug rather than something to report to the user (FS-08 "Warning codes: none").
/// </summary>
/// <remarks>
/// Two FS-08 §7 clauses need no runtime check and are satisfied structurally: "glyph counts ==
/// advances" holds because <see cref="IrGlyph"/> carries its own advance, and "ops after
/// <c>restore</c> at depth 0 never rely on clip" follows from the balanced-save and
/// clip-inside-save checks below.
/// </remarks>
public static class IrValidator
{
    /// <summary>Smallest page side PDF accepts, pt (FS-08 §7).</summary>
    public const double MinPageSidePt = 1.0;

    /// <summary>Largest page side PDF accepts, pt (FS-08 §7).</summary>
    public const double MaxPageSidePt = 14400.0;

    /// <summary>
    /// The largest geometry value an IR document may carry, in points: the largest real number a PDF reader can
    /// hold (ISO 32000-1 Annex C, table C.1: about 3.403 × 10^38), which is also the largest one the PNG
    /// back-end's single-precision canvas can. A file can state a larger one, in an SVG picture or in a
    /// guide formula, so the layout refuses a number long before it comes here.
    /// </summary>
    public const double MaxMagnitudePt = float.MaxValue;

    private const int Sha256HexLength = 64;

    /// <summary>Validates a document.</summary>
    /// <param name="document">The document to check.</param>
    /// <returns>Every finding, in walk order; <see cref="IrValidationResult.IsValid"/> is true when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public static IrValidationResult Validate(DocumentIr document)
    {
        ArgumentNullException.ThrowIfNull(document);

        List<IrValidationError> errors = [];

        string version = IrJson.VersionOf(document.Pages);
        if (!string.Equals(document.IrVersion, version, StringComparison.Ordinal))
        {
            Add(
                errors,
                IrValidationErrorCode.UnsupportedIrVersion,
                "irVersion",
                FormattableString.Invariant($"'{document.IrVersion}' is not IR {version}: a document is {IrJson.IrVersionWithTiles} if a fill of it repeats a picture, else {IrJson.IrVersionWithLinks} if a page of it carries links, else {IrJson.IrVersion} (FS-08 §2)."));
        }

        CheckSha256(errors, document.Meta.SourceSha256, "meta.sourceSha256");
        CheckFonts(errors, document.Fonts);
        CheckImages(errors, document.Images);

        for (int p = 0; p < document.Pages.Count; p++)
        {
            CheckPage(errors, document, document.Pages[p], FormattableString.Invariant($"pages[{p}]"));
        }

        return errors.Count == 0 ? IrValidationResult.Valid : new IrValidationResult(errors);
    }

    private static void CheckFonts(List<IrValidationError> errors, IReadOnlyList<IrFont> fonts)
    {
        for (int i = 0; i < fonts.Count; i++)
        {
            IrFont font = fonts[i];
            string path = FormattableString.Invariant($"fonts[{i}]");

            if (font.Id != i)
            {
                Add(
                    errors,
                    IrValidationErrorCode.NonDenseResourceId,
                    path + ".id",
                    FormattableString.Invariant($"font id {font.Id} is at index {i}; ids are dense, 0-based and assigned in order of first use (FS-08 §3)."));
            }

            if (font.Weight is not 400 and not 700)
            {
                Add(
                    errors,
                    IrValidationErrorCode.InvalidFontWeight,
                    path + ".weight",
                    FormattableString.Invariant($"weight {font.Weight} is not 400 or 700, the only weights Excel produces (FS-08 §3)."));
            }

            CheckSha256(errors, font.SourceSha256, path + ".sourceSha256");
        }
    }

    private static void CheckImages(List<IrValidationError> errors, IReadOnlyList<IrImage> images)
    {
        for (int i = 0; i < images.Count; i++)
        {
            IrImage image = images[i];
            string path = FormattableString.Invariant($"images[{i}]");

            if (image.Id != i)
            {
                Add(
                    errors,
                    IrValidationErrorCode.NonDenseResourceId,
                    path + ".id",
                    FormattableString.Invariant($"image id {image.Id} is at index {i}; ids are dense, 0-based and assigned in order of first use (FS-08 §3)."));
            }

            if (!string.Equals(image.Codec, "jpeg", StringComparison.Ordinal) &&
                !string.Equals(image.Codec, "png", StringComparison.Ordinal))
            {
                Add(
                    errors,
                    IrValidationErrorCode.UnsupportedImageCodec,
                    path + ".codec",
                    FormattableString.Invariant($"codec '{image.Codec}' is not 'jpeg' or 'png'; everything else is transcoded to png upstream (FS-08 §3)."));
            }

            CheckSha256(errors, image.Sha256, path + ".sha256");
        }
    }

    private static void CheckPage(List<IrValidationError> errors, DocumentIr document, IrPage page, string path)
    {
        CheckPageSide(errors, page.WidthPt, path + ".widthPt");
        CheckPageSide(errors, page.HeightPt, path + ".heightPt");

        int saveDepth = 0;

        for (int o = 0; o < page.Ops.Count; o++)
        {
            IrOp op = page.Ops[o];
            string opPath = FormattableString.Invariant($"{path}.ops[{o}]");

            switch (op)
            {
                case IrSaveOp:
                    saveDepth++;
                    break;

                case IrRestoreOp:
                    if (saveDepth == 0)
                    {
                        Add(
                            errors,
                            IrValidationErrorCode.UnbalancedRestore,
                            opPath,
                            "restore at save depth 0: save and restore must balance within the page (FS-08 §7).");
                    }
                    else
                    {
                        saveDepth--;
                    }

                    break;

                case IrClipRectOp clipRect:
                    if (saveDepth == 0)
                    {
                        Add(
                            errors,
                            IrValidationErrorCode.ClipOutsideSave,
                            opPath,
                            "clipRect at save depth 0 would leak into every later op: clip only inside a save/restore pair (FS-08 §7).");
                    }

                    CheckRect(errors, clipRect.Rect, opPath + ".rect");
                    break;

                case IrFillRectOp fillRect:
                    CheckRect(errors, fillRect.Rect, opPath + ".rect");
                    CheckTile(errors, fillRect.Tile, opPath + ".tile");
                    break;

                case IrLineOp line:
                    CheckFinite(errors, line.X1, opPath + ".x1");
                    CheckFinite(errors, line.Y1, opPath + ".y1");
                    CheckFinite(errors, line.X2, opPath + ".x2");
                    CheckFinite(errors, line.Y2, opPath + ".y2");
                    CheckLength(errors, line.WidthPt, opPath + ".widthPt");
                    CheckDash(errors, line.Dash, opPath + ".dash");
                    break;

                case IrFillPathOp fillPath:
                    CheckPath(errors, fillPath.Path, opPath + ".path");
                    CheckEnum(errors, fillPath.FillRule, opPath + ".fillRule");
                    CheckTile(errors, fillPath.Tile, opPath + ".tile");
                    break;

                case IrStrokePathOp strokePath:
                    CheckPath(errors, strokePath.Path, opPath + ".path");
                    CheckLength(errors, strokePath.WidthPt, opPath + ".widthPt");
                    CheckDash(errors, strokePath.Dash, opPath + ".dash");
                    CheckEnum(errors, strokePath.Cap, opPath + ".cap");
                    CheckEnum(errors, strokePath.Join, opPath + ".join");
                    break;

                case IrTextOp text:
                    CheckText(errors, document, text, opPath);
                    break;

                case IrImageOp image:
                    if (image.ImageId < 0 || image.ImageId >= document.Images.Count)
                    {
                        Add(
                            errors,
                            IrValidationErrorCode.UnknownImageId,
                            opPath + ".imageId",
                            FormattableString.Invariant($"imageId {image.ImageId} does not resolve: the document declares {document.Images.Count} image(s) (FS-08 §7)."));
                    }

                    CheckRect(errors, image.Rect, opPath + ".rect");
                    break;

                default:
                    break;
            }
        }

        if (saveDepth > 0)
        {
            Add(
                errors,
                IrValidationErrorCode.UnbalancedSave,
                path + ".ops",
                FormattableString.Invariant($"the page ends with {saveDepth} unclosed save op(s): save and restore must balance within the page (FS-08 §7)."));
        }

        IReadOnlyList<IrLink> links = page.Links ?? [];
        for (int l = 0; l < links.Count; l++)
        {
            CheckLink(errors, document, links[l], FormattableString.Invariant($"{path}.links[{l}]"));
        }
    }

    private static void CheckLink(List<IrValidationError> errors, DocumentIr document, IrLink link, string linkPath)
    {
        CheckRect(errors, link.Rect, linkPath + ".rect");

        if ((link.Uri is null) == (link.Target is null))
        {
            Add(
                errors,
                IrValidationErrorCode.LinkWithoutOneTarget,
                linkPath,
                "a link leads to one place: it has either a uri or a target (FS-08 §3.3).");
        }

        if (link.Uri is { } uri && !IrLinkUri.IsValid(uri))
        {
            Add(
                errors,
                IrValidationErrorCode.InvalidLinkUri,
                linkPath + ".uri",
                FormattableString.Invariant($"only an http, https or mailto address of at most {IrLinkUri.MaxLength} visible ASCII characters may stand in a document (FS-08 §3.3, FS-12 T16)."));
        }

        if (link.Target is { } target)
        {
            if (target.Page < 0 || target.Page >= document.Pages.Count)
            {
                Add(
                    errors,
                    IrValidationErrorCode.UnknownLinkPage,
                    linkPath + ".target.page",
                    FormattableString.Invariant($"page {target.Page} does not resolve: the document has {document.Pages.Count} page(s) (FS-08 §7)."));
            }

            CheckFinite(errors, target.XPt, linkPath + ".target.xPt");
            CheckFinite(errors, target.YPt, linkPath + ".target.yPt");
        }
    }

    private static void CheckText(List<IrValidationError> errors, DocumentIr document, IrTextOp text, string opPath)
    {
        if (text.FontId < 0 || text.FontId >= document.Fonts.Count)
        {
            Add(
                errors,
                IrValidationErrorCode.UnknownFontId,
                opPath + ".fontId",
                FormattableString.Invariant($"fontId {text.FontId} does not resolve: the document declares {document.Fonts.Count} font(s) (FS-08 §7)."));
        }

        CheckLength(errors, text.SizePt, opPath + ".sizePt");
        CheckFinite(errors, text.XPt, opPath + ".xPt");
        CheckFinite(errors, text.YBaselinePt, opPath + ".yBaselinePt");
        CheckEnum(errors, text.Dir, opPath + ".dir");

        if (text.Glyphs.Count > 0 && text.Unicode.Length == 0)
        {
            Add(
                errors,
                IrValidationErrorCode.MissingUnicode,
                opPath + ".unicode",
                "a run with glyphs must carry its logical-order text so the PDF emitter can build ToUnicode CMaps (FS-08 §2 rule 3, §7).");
        }

        for (int g = 0; g < text.Glyphs.Count; g++)
        {
            IrGlyph glyph = text.Glyphs[g];
            string glyphPath = FormattableString.Invariant($"{opPath}.glyphs[{g}]");
            CheckFinite(errors, glyph.AdvPt, glyphPath + ".advPt");
            CheckFinite(errors, glyph.DxPt, glyphPath + ".dxPt");
            CheckFinite(errors, glyph.DyPt, glyphPath + ".dyPt");
        }
    }

    private static void CheckPath(List<IrValidationError> errors, IReadOnlyList<IrPathSeg> path, string pathPath)
    {
        if (path.Count == 0)
        {
            Add(errors, IrValidationErrorCode.EmptyPath, pathPath, "a path needs at least one segment (FS-08 §3.1).");
            return;
        }

        if (path[0].Cmd != 'M')
        {
            Add(
                errors,
                IrValidationErrorCode.PathMustStartWithMoveTo,
                pathPath + "[0].cmd",
                FormattableString.Invariant($"a path starts with M, not '{path[0].Cmd}': there is no current point otherwise (FS-08 §3.1)."));
        }

        for (int s = 0; s < path.Count; s++)
        {
            IrPathSeg seg = path[s];
            string segPath = FormattableString.Invariant($"{pathPath}[{s}]");

            int expectedArgs = seg.Cmd switch
            {
                'M' => 2,
                'L' => 2,
                'C' => 6,
                'Z' => 0,
                _ => -1,
            };

            if (expectedArgs < 0)
            {
                Add(
                    errors,
                    IrValidationErrorCode.InvalidPathCommand,
                    segPath + ".cmd",
                    FormattableString.Invariant($"'{seg.Cmd}' is not a path command; IR 1.0 allows only M, L, C and Z (FS-08 §3.1)."));
                continue;
            }

            if (seg.Args.Length != expectedArgs)
            {
                Add(
                    errors,
                    IrValidationErrorCode.InvalidPathArgumentCount,
                    segPath + ".args",
                    FormattableString.Invariant($"'{seg.Cmd}' takes {expectedArgs} argument(s) but has {seg.Args.Length} (FS-08 §3.1)."));
            }

            for (int a = 0; a < seg.Args.Length; a++)
            {
                CheckFinite(errors, seg.Args[a], FormattableString.Invariant($"{segPath}.args[{a}]"));
            }
        }
    }

    private static void CheckTile(List<IrValidationError> errors, IrTile? tile, string path)
    {
        if (tile is null)
        {
            return;
        }

        if (CheckFinite(errors, tile.SizePt, path + ".sizePt") && tile.SizePt <= 0.0)
        {
            Add(
                errors,
                IrValidationErrorCode.NegativeLength,
                path + ".sizePt",
                FormattableString.Invariant($"{tile.SizePt} is no size of a picture that repeats (FS-08 §3.1)."));
        }
        CheckFinite(errors, tile.X, path + ".x");
        CheckFinite(errors, tile.Y, path + ".y");
    }

    private static void CheckDash(List<IrValidationError> errors, IReadOnlyList<double>? dash, string path)
    {
        if (dash is null)
        {
            return;
        }

        if (dash.Count == 0)
        {
            Add(errors, IrValidationErrorCode.EmptyDash, path, "an empty dash array is not a solid stroke: omit dash instead (FS-08 §3.1).");
            return;
        }

        for (int i = 0; i < dash.Count; i++)
        {
            CheckLength(errors, dash[i], FormattableString.Invariant($"{path}[{i}]"));
        }
    }

    private static void CheckRect(List<IrValidationError> errors, IrRect rect, string path)
    {
        CheckFinite(errors, rect.X, path + ".x");
        CheckFinite(errors, rect.Y, path + ".y");
        CheckLength(errors, rect.W, path + ".w");
        CheckLength(errors, rect.H, path + ".h");
    }

    private static void CheckPageSide(List<IrValidationError> errors, double value, string path)
    {
        if (!CheckFinite(errors, value, path))
        {
            return;
        }

        if (value < MinPageSidePt || value > MaxPageSidePt)
        {
            Add(
                errors,
                IrValidationErrorCode.PageSizeOutOfRange,
                path,
                FormattableString.Invariant($"{value} pt is outside the {MinPageSidePt}…{MaxPageSidePt} pt PDF page-size range (FS-08 §7)."));
        }
    }

    private static void CheckLength(List<IrValidationError> errors, double value, string path)
    {
        if (!CheckFinite(errors, value, path))
        {
            return;
        }

        if (value < 0.0)
        {
            Add(
                errors,
                IrValidationErrorCode.NegativeLength,
                path,
                FormattableString.Invariant($"{value} is negative; lengths and sizes are non-negative (FS-00 §6)."));
        }
    }

    private static bool CheckFinite(List<IrValidationError> errors, double value, string path)
    {
        if (Math.Abs(value) <= MaxMagnitudePt)
        {
            return true;
        }

        if (double.IsFinite(value))
        {
            Add(
                errors,
                IrValidationErrorCode.MagnitudeOutOfRange,
                path,
                FormattableString.Invariant($"{value} is further from zero than any real number of a PDF, {MaxMagnitudePt} (FS-08 §7)."));
            return false;
        }

        Add(
            errors,
            IrValidationErrorCode.NonFiniteValue,
            path,
            FormattableString.Invariant($"{value} is not finite; all IR geometry is finite and non-NaN (FS-08 §7)."));
        return false;
    }

    private static void CheckEnum<TEnum>(List<IrValidationError> errors, TEnum value, string path)
        where TEnum : struct, Enum
    {
        if (Enum.IsDefined(value))
        {
            return;
        }

        Add(
            errors,
            IrValidationErrorCode.UndefinedEnumValue,
            path,
            FormattableString.Invariant($"{typeof(TEnum).Name} value {value:D} is not defined in IR 1.0 (FS-08 §3.1)."));
    }

    private static void CheckSha256(List<IrValidationError> errors, string value, string path)
    {
        if (value.Length == Sha256HexLength && IsLowercaseHex(value))
        {
            return;
        }

        Add(
            errors,
            IrValidationErrorCode.InvalidSha256,
            path,
            FormattableString.Invariant($"'{value}' is not a SHA-256 digest: {Sha256HexLength} lowercase hex characters (FS-08 §3)."));
    }

    private static bool IsLowercaseHex(string value)
    {
        foreach (char c in value)
        {
            bool isHexDigit = c is >= '0' and <= '9' or >= 'a' and <= 'f';
            if (!isHexDigit)
            {
                return false;
            }
        }

        return true;
    }

    private static void Add(List<IrValidationError> errors, IrValidationErrorCode code, string path, string message) =>
        errors.Add(new IrValidationError(code, path, message));
}
