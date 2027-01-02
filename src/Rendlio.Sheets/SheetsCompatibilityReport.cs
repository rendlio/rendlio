using Rendlio.Report;

namespace Rendlio.Sheets;

/// <summary>
/// The verdict of a conversion. A conversion that comes back has one of the first three, and its document was written.
/// The others stand only in the report of an exception.
/// </summary>
/// <remarks>The numbers are the exit codes of the command line.</remarks>
public enum SheetsConversionStatus
{
    /// <summary>The library knows of nothing in the document that differs from what Excel prints.</summary>
    Success = 0,

    /// <summary>Something in the document is drawn with a known difference, or should be looked at.</summary>
    Warnings = 1,

    /// <summary>
    /// The workbook has content that is not in the document. In the report of a
    /// <see cref="SheetsConversionException"/>: a formula that <see cref="SheetsRecalculation.Strict"/> asked for and
    /// that cannot be calculated as Excel does it.
    /// </summary>
    UnsupportedContent = 2,

    /// <summary>
    /// Only with a <see cref="SheetsInvalidInputException"/>: the file is not a workbook that can be read, it has nothing
    /// to print, or it has not got what the options ask for.
    /// </summary>
    InvalidInput = 3,

    /// <summary>
    /// Only with a <see cref="SheetsResourceLimitException"/>: the time, the memory or a size reached its limit.
    /// </summary>
    ResourceLimit = 4,

    /// <summary>
    /// Only with a <see cref="SheetsConversionException"/>: a fault in the library, or
    /// <see cref="SheetsRecalculation.Strict"/> on a system where the library cannot calculate.
    /// </summary>
    Error = 5,
}

/// <summary>What was done with a feature that the report lists.</summary>
public enum SheetsFeatureStatus
{
    // 0 is kept for a feature that is drawn as it should be, should a report ever list those.

    /// <summary>Drawn with a known difference, which <see cref="SheetsReportFeature.Detail"/> names.</summary>
    Approximated = 1,

    /// <summary>In the workbook and not drawn.</summary>
    Unsupported = 2,

    /// <summary>
    /// In the workbook and left aside: because it is not meant for a page, such as a macro; because the file lacks a part
    /// of it, such as the result of a formula, whose cell prints empty; or because it is over a limit, such as a picture
    /// with too many pixels. <see cref="SheetsReportFeature.Detail"/> says which.
    /// </summary>
    Skipped = 3,
}

/// <summary>How much a warning matters.</summary>
public enum SheetsWarningSeverity
{
    /// <summary>A note. It does not change the verdict.</summary>
    Info = 0,

    /// <summary>Something to look at.</summary>
    Warning = 1,

    /// <summary>Something that can end the conversion.</summary>
    Error = 2,
}

/// <summary>
/// The compatibility report of one conversion: where the library knows that the document differs from what Excel prints,
/// or may. The properties hold what a program acts on; <see cref="ToJson"/> gives all of it, as the command line writes
/// it with <c>--report</c>.
/// </summary>
public sealed class SheetsCompatibilityReport
{
    private readonly CompatibilityReport _report;

    internal SheetsCompatibilityReport(CompatibilityReport report)
    {
        _report = report;
        Status = (SheetsConversionStatus)report.Result.ExitCode;
        Sheets = Array.AsReadOnly([.. report.Sheets.Select(static row => new SheetsReportSheet(row))]);
        Features = Array.AsReadOnly([.. report.Features.Select(static row => new SheetsReportFeature(row))]);
        Warnings = Array.AsReadOnly([.. report.Warnings.Select(static row => new SheetsReportWarning(row))]);
        FontSubstitutions = Array.AsReadOnly(
            [.. report.Fonts.Substitutions.Select(static row => new SheetsReportFontSubstitution(row))]);
        MissingFonts = Array.AsReadOnly([.. report.Fonts.Missing]);
    }

    /// <summary>The version of Rendlio Sheets that ran.</summary>
    public string EngineVersion => _report.Engine.Version;

    /// <summary>The verdict.</summary>
    public SheetsConversionStatus Status { get; }

    /// <summary>How many pages were written. Zero when the conversion did not finish.</summary>
    public int PageCount => _report.PageCount;

    /// <summary>The sheets of the workbook in their order, printed or not.</summary>
    public IReadOnlyList<SheetsReportSheet> Sheets { get; }

    /// <summary>
    /// What was drawn with a known difference, not drawn, or left aside. What was drawn as it should be is not
    /// listed.
    /// </summary>
    public IReadOnlyList<SheetsReportFeature> Features { get; }

    /// <summary>The warnings, the most severe first.</summary>
    public IReadOnlyList<SheetsReportWarning> Warnings { get; }

    /// <summary>The fonts the workbook asks for that were replaced by another.</summary>
    public IReadOnlyList<SheetsReportFontSubstitution> FontSubstitutions { get; }

    /// <summary>
    /// The fonts the workbook asks for that the library neither has nor knows a stand-in for, so that a general one was
    /// taken. <see cref="SheetsConversionOptions.FontDirectories"/> gives it the right ones.
    /// </summary>
    public IReadOnlyList<string> MissingFonts { get; }

    /// <summary>
    /// The whole report as JSON, in the form of <c>https://rendlio.com/schemas/compat-report/v1.json</c>.
    /// </summary>
    /// <returns>The JSON text, which ends with a line feed.</returns>
    public string ToJson() => CompatibilityReportSerializer.ToJson(_report);
}

/// <summary>One sheet of the workbook.</summary>
public sealed class SheetsReportSheet
{
    internal SheetsReportSheet(SheetEntry row)
    {
        Name = row.Name;
        Index = row.Index;
        Printed = row.Printed;
        Hidden = row.Hidden;
        PageCount = row.Pages;
        FileName = row.Output;
    }

    /// <summary>The name of the sheet.</summary>
    public string Name { get; }

    /// <summary>Its place in the workbook, from zero.</summary>
    public int Index { get; }

    /// <summary>Whether it has a page.</summary>
    public bool Printed { get; }

    /// <summary>Whether the workbook hides it.</summary>
    public bool Hidden { get; }

    /// <summary>How many pages it takes, or <see langword="null"/> when it was not laid out.</summary>
    public int? PageCount { get; }

    /// <summary>
    /// The name of its own document, or <see langword="null"/>. Only a PDF written with
    /// <see cref="SheetsConversionOptions.SplitSheets"/> has one.
    /// </summary>
    public string? FileName { get; }
}

/// <summary>What was done with one feature of the workbook, over all the places it stands.</summary>
public sealed class SheetsReportFeature
{
    internal SheetsReportFeature(FeatureEntry row)
    {
        Id = row.Id;
        Status = row.Status switch
        {
            FeatureStatus.Approximated => SheetsFeatureStatus.Approximated,
            FeatureStatus.Unsupported => SheetsFeatureStatus.Unsupported,
            FeatureStatus.Skipped => SheetsFeatureStatus.Skipped,
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.Status, null),
        };
        Count = row.Count;
        Detail = row.Detail is null ? null : Conversion.WithProperties(row.Detail);
        Locations = Array.AsReadOnly([.. row.Locations.Select(static place => new SheetsReportLocation(place))]);
        LocationsTruncated = row.LocationsTruncated;
    }

    /// <summary>The id of the feature, such as <c>F-CHT-bar-clustered</c>.</summary>
    public string Id { get; }

    /// <summary>What was done with it.</summary>
    public SheetsFeatureStatus Status { get; }

    /// <summary>How often it was met.</summary>
    public int Count { get; }

    /// <summary>
    /// What differs or is missing, in words, in English; or <see langword="null"/>. It names an option by its property, as
    /// <see cref="SheetsReportWarning.Message"/> does.
    /// </summary>
    public string? Detail { get; }

    /// <summary>Where it stands. A long list is cut; see <see cref="LocationsTruncated"/>.</summary>
    public IReadOnlyList<SheetsReportLocation> Locations { get; }

    /// <summary>Whether there are more places than <see cref="Locations"/> lists.</summary>
    public bool LocationsTruncated { get; }
}

/// <summary>One warning.</summary>
public sealed class SheetsReportWarning
{
    internal SheetsReportWarning(ReportWarning row)
    {
        Code = row.Code;
        Severity = row.Severity switch
        {
            WarningSeverity.Info => SheetsWarningSeverity.Info,
            WarningSeverity.Warn => SheetsWarningSeverity.Warning,
            WarningSeverity.Error => SheetsWarningSeverity.Error,
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.Severity, null),
        };
        Message = Conversion.WithProperties(row.Message);
        Location = row.Location is null ? null : new SheetsReportLocation(row.Location);
    }

    /// <summary>
    /// The code, <c>W</c> and four digits. <see href="https://rendlio.com/docs/reference/warning-codes"/> explains each.
    /// </summary>
    public string Code { get; }

    /// <summary>How much it matters.</summary>
    public SheetsWarningSeverity Severity { get; }

    /// <summary>
    /// The warning in words, in English. Where <see cref="SheetsCompatibilityReport.ToJson"/> names an option of the
    /// command, this names the property of <see cref="SheetsConversionOptions"/>.
    /// </summary>
    public string Message { get; }

    /// <summary>Where it stands, or <see langword="null"/> when it is about the whole workbook.</summary>
    public SheetsReportLocation? Location { get; }
}

/// <summary>A place in the workbook. At least one of its properties is set.</summary>
public sealed class SheetsReportLocation
{
    internal SheetsReportLocation(ReportLocation place)
    {
        Sheet = place.Sheet;
        Reference = place.Ref;
        ObjectId = place.ObjectId;
    }

    /// <summary>The name of the sheet, or <see langword="null"/>.</summary>
    public string? Sheet { get; }

    /// <summary>The cell or range, such as <c>B7</c> or <c>A1:C30</c>, or <see langword="null"/>.</summary>
    public string? Reference { get; }

    /// <summary>
    /// The name of the chart, picture or defined name, such as <c>Chart 1</c>, or of the part inside the file, such as
    /// <c>xl/styles.xml</c>; or <see langword="null"/>.
    /// </summary>
    public string? ObjectId { get; }
}

/// <summary>A font that was replaced by another.</summary>
public sealed class SheetsReportFontSubstitution
{
    internal SheetsReportFontSubstitution(FontSubstitution row)
    {
        Requested = row.Requested;
        Used = row.Used;
    }

    /// <summary>The font the workbook asks for.</summary>
    public string Requested { get; }

    /// <summary>The font that was used.</summary>
    public string Used { get; }
}
