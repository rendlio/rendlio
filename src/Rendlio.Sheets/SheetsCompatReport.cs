using Rendlio.Report;

namespace Rendlio.Sheets;

/// <summary>The verdict of a conversion. The numbers are the exit codes of the command line.</summary>
public enum SheetsConversionStatus
{
    /// <summary>Nothing to report.</summary>
    Success = 0,

    /// <summary>The document was written, and something in it should be looked at.</summary>
    Warnings = 1,

    /// <summary>The document was written without some content that cannot be drawn.</summary>
    UnsupportedContent = 2,

    /// <summary>The file is not a workbook that can be read, or it has not got what the options ask for.</summary>
    InvalidInput = 3,

    /// <summary>A limit was reached: time, memory or size.</summary>
    ResourceLimit = 4,

    /// <summary>A fault in the library.</summary>
    Error = 5,
}

/// <summary>What was done with a feature of the workbook.</summary>
public enum SheetsFeatureStatus
{
    /// <summary>Drawn.</summary>
    Rendered = 0,

    /// <summary>Drawn with a known difference, which <see cref="SheetsReportFeature.Detail"/> names.</summary>
    Approximated = 1,

    /// <summary>In the workbook and not drawn.</summary>
    Unsupported = 2,

    /// <summary>In the workbook and not meant to be printed.</summary>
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
/// The compatibility report of one conversion. The properties hold what a program acts on; <see cref="ToJson"/>
/// gives all of it, as the command line writes it with <c>--report</c>.
/// </summary>
public sealed class SheetsCompatReport
{
    private readonly CompatibilityReport _report;

    internal SheetsCompatReport(CompatibilityReport report)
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

    /// <summary>What was drawn with a difference, not drawn, or left out on purpose.</summary>
    public IReadOnlyList<SheetsReportFeature> Features { get; }

    /// <summary>The warnings, the most severe first.</summary>
    public IReadOnlyList<SheetsReportWarning> Warnings { get; }

    /// <summary>The fonts the workbook asks for that were replaced by another.</summary>
    public IReadOnlyList<SheetsReportFontSubstitution> FontSubstitutions { get; }

    /// <summary>The fonts the workbook asks for that were not found.</summary>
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
    /// <see cref="SheetsConvertOptions.SplitSheets"/> has one.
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
            FeatureStatus.Rendered => SheetsFeatureStatus.Rendered,
            FeatureStatus.Approximated => SheetsFeatureStatus.Approximated,
            FeatureStatus.Unsupported => SheetsFeatureStatus.Unsupported,
            FeatureStatus.Skipped => SheetsFeatureStatus.Skipped,
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.Status, null),
        };
        Count = row.Count;
        Detail = row.Detail;
        Locations = Array.AsReadOnly([.. row.Locations.Select(static place => new SheetsReportLocation(place))]);
        LocationsTruncated = row.LocationsTruncated;
    }

    /// <summary>The id of the feature, such as <c>F-CHT-bar-clustered</c>.</summary>
    public string Id { get; }

    /// <summary>What was done with it.</summary>
    public SheetsFeatureStatus Status { get; }

    /// <summary>How often it was met.</summary>
    public int Count { get; }

    /// <summary>The difference in words, or <see langword="null"/>.</summary>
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
        Message = row.Message;
        Location = row.Location is null ? null : new SheetsReportLocation(row.Location);
    }

    /// <summary>The code, <c>W</c> and four digits.</summary>
    public string Code { get; }

    /// <summary>How much it matters.</summary>
    public SheetsWarningSeverity Severity { get; }

    /// <summary>The warning in words, in English.</summary>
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
        PartId = place.ObjectId;
    }

    /// <summary>The name of the sheet, or <see langword="null"/>.</summary>
    public string? Sheet { get; }

    /// <summary>The cell or range, such as <c>B7</c> or <c>A1:C30</c>, or <see langword="null"/>.</summary>
    public string? Reference { get; }

    /// <summary>The drawing, chart or part inside the file, or <see langword="null"/>.</summary>
    public string? PartId { get; }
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
