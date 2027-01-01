namespace Rendlio.Ir;

/// <summary>
/// What an <see cref="IrValidator"/> finding is. Every code corresponds to a row of the FS-08 §7
/// check table. These are not warning codes: FS-08 declares none, because an invalid IR document
/// is an engine bug (exit 5), never something the user can act on (FS-00 §8).
/// </summary>
public enum IrValidationErrorCode
{
    /// <summary><see cref="DocumentIr.IrVersion"/> is not the one its pages call for (<see cref="IrJson.VersionOf"/>).</summary>
    UnsupportedIrVersion,

    /// <summary>A hash field is not 64 lowercase hex characters.</summary>
    InvalidSha256,

    /// <summary>A font weight other than 400 or 700 — the only weights Excel produces.</summary>
    InvalidFontWeight,

    /// <summary>An image codec other than <c>"jpeg"</c> or <c>"png"</c>.</summary>
    UnsupportedImageCodec,

    /// <summary>A font or image id is not equal to its index; ids must be dense, 0-based and in order of first use.</summary>
    NonDenseResourceId,

    /// <summary>A <see cref="IrTextOp.FontId"/> does not resolve against <see cref="DocumentIr.Fonts"/>.</summary>
    UnknownFontId,

    /// <summary>An <see cref="IrImageOp.ImageId"/> does not resolve against <see cref="DocumentIr.Images"/>.</summary>
    UnknownImageId,

    /// <summary>A page side is outside 1 pt … 14400 pt, the PDF page-size limit.</summary>
    PageSizeOutOfRange,

    /// <summary>A geometry value is NaN or infinite.</summary>
    NonFiniteValue,

    /// <summary>
    /// A geometry value is further from zero than <see cref="IrValidator.MaxMagnitudePt"/>, the largest real
    /// number a PDF reader can hold.
    /// </summary>
    MagnitudeOutOfRange,

    /// <summary>A width, height, size or dash length is negative, or a picture that repeats (<see cref="IrTile"/>) has no size.</summary>
    NegativeLength,

    /// <summary>The page ends with unclosed <see cref="IrSaveOp"/> ops.</summary>
    UnbalancedSave,

    /// <summary>An <see cref="IrRestoreOp"/> appears at save depth 0.</summary>
    UnbalancedRestore,

    /// <summary>An <see cref="IrClipRectOp"/> appears at save depth 0, where it would leak into later ops.</summary>
    ClipOutsideSave,

    /// <summary>A text op carries glyphs but an empty <see cref="IrTextOp.Unicode"/>, which breaks text extraction.</summary>
    MissingUnicode,

    /// <summary>A path has no segments.</summary>
    EmptyPath,

    /// <summary>A path does not start with <c>M</c>, so it has no current point.</summary>
    PathMustStartWithMoveTo,

    /// <summary>A path command is not one of <c>M</c>, <c>L</c>, <c>C</c>, <c>Z</c>.</summary>
    InvalidPathCommand,

    /// <summary>A path segment has the wrong number of arguments for its command.</summary>
    InvalidPathArgumentCount,

    /// <summary>A <c>dash</c> array is present but empty; a solid stroke is expressed by omitting it.</summary>
    EmptyDash,

    /// <summary>An enum value outside the set IR 1.0 defines (a cast from an out-of-range integer).</summary>
    UndefinedEnumValue,

    /// <summary>A link that has neither an address nor a target, or both.</summary>
    LinkWithoutOneTarget,

    /// <summary>A link's address is one <see cref="IrLinkUri.IsValid"/> refuses.</summary>
    InvalidLinkUri,

    /// <summary>A link's <see cref="IrDestination.Page"/> names no page of the document.</summary>
    UnknownLinkPage,
}

/// <summary>One IR validation finding.</summary>
/// <param name="Code">Which check failed.</param>
/// <param name="Path">Where it failed, as a JSON path into the canonical form, e.g. <c>pages[0].ops[3].rect.w</c>.</param>
/// <param name="Message">What is wrong and what the contract requires.</param>
public sealed record IrValidationError(IrValidationErrorCode Code, string Path, string Message)
{
    /// <summary>Renders the finding as <c>path: message</c> for logs and test output.</summary>
    /// <returns>The single-line rendering.</returns>
    public override string ToString() => Path + ": " + Message;
}

/// <summary>The outcome of validating a document; findings are ordered as the walk encountered them.</summary>
/// <param name="Errors">Every failed check.</param>
public sealed record IrValidationResult(IReadOnlyList<IrValidationError> Errors)
{
    /// <summary>A result with no findings.</summary>
    public static IrValidationResult Valid { get; } = new(Array.Empty<IrValidationError>());

    /// <summary>True when the document satisfies every FS-08 §7 check.</summary>
    public bool IsValid => Errors.Count == 0;
}
