using System.Globalization;
using Rendlio.Cli;
using Rendlio.Engine;
using Rendlio.Layout;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Render.Png;
using Rendlio.Report;

namespace Rendlio.Sheets;

// The options as the engine takes them, every value checked before the workbook is opened. What is allowed is asked
// of the same code the command line asks, so that the two cannot accept different values.
internal sealed record CheckedOptions(ConvertOptions Options, ResourceLimits Limits)
{
    // Whether the run writes several files into a folder and not one document.
    internal bool WritesASet => Options.SplitSheets || Options.Format == OutputFormat.Png;

    internal static CheckedOptions From(SheetsConvertOptions options, DateOnly today)
    {
        SandboxPolicy sandbox = SandboxPolicy.Current;
        string[] fontDirectories = Entries(options, options.FontDirectories, nameof(options.FontDirectories));

        if (sandbox.IsEnabled && (fontDirectories.Length > 0 || options.UseSystemFonts))
        {
            throw new InvalidOperationException(
                $"{ResourceLimitRegistry.SandboxVariable}=1 is set for this process, and it refuses "
                + $"{nameof(options.FontDirectories)} and {nameof(options.UseSystemFonts)}.");
        }

        if (sandbox.IsEnabled && options.Recalculate == SheetsRecalculation.StrictV1)
        {
            throw new InvalidOperationException(
                $"{ResourceLimitRegistry.SandboxVariable}=1 is set for this process, and it refuses "
                + $"{nameof(options.Recalculate)} {nameof(SheetsRecalculation.StrictV1)}.");
        }

        (PageSelection pages, string[]? sheets, string[] ranges) = ReadSelection(options);
        RequirePictures(options);
        (RegionalProfile? profile, string culture) = ReadRegion(options);

        return new CheckedOptions(
            new ConvertOptions
            {
                Format = ReadFormat(options),
                Pages = pages.Canonical,
                Sheets = sheets,
                ActiveSheet = options.ActiveSheetOnly,
                Ranges = ranges,
                SplitSheets = options.SplitSheets,
                DefaultPaper = ReadPaper(options),
                Dpi = options.Dpi,
                PngPattern = options.PngPattern,
                Title = options.Title,
                Culture = culture,
                RegionalProfile = profile,
                FontsDirs = fontDirectories,
                UseSystemFonts = options.UseSystemFonts,
                Recalculate = sandbox.IsEnabled ? RecalcMode.Off : ReadRecalculation(options),
                ReferenceDate = options.ReferenceDate ?? today,
                Deterministic = options.Deterministic,
                Sandbox = sandbox.IsEnabled,
            },
            ReadLimits(options));
    }

    private static OutputFormat ReadFormat(SheetsConvertOptions options) => options.Format switch
    {
        SheetsOutputFormat.Pdf => OutputFormat.Pdf,
        SheetsOutputFormat.PdfA => OutputFormat.PdfA,
        SheetsOutputFormat.Png => OutputFormat.Png,
        _ => throw new ArgumentOutOfRangeException(
            nameof(options), options.Format, $"{nameof(options.Format)}: there is no such format."),
    };

    private static RecalcMode ReadRecalculation(SheetsConvertOptions options) => options.Recalculate switch
    {
        SheetsRecalculation.Auto => RecalcMode.Auto,
        SheetsRecalculation.Off => RecalcMode.Off,
        SheetsRecalculation.StrictV1 => RecalcMode.StrictV1,
        _ => throw new ArgumentOutOfRangeException(
            nameof(options), options.Recalculate, $"{nameof(options.Recalculate)}: there is no such value."),
    };

    private static DefaultPaper ReadPaper(SheetsConvertOptions options) => options.DefaultPaper switch
    {
        SheetsPaperSize.Letter => DefaultPaper.Letter,
        SheetsPaperSize.Legal => DefaultPaper.Legal,
        SheetsPaperSize.A3 => DefaultPaper.A3,
        SheetsPaperSize.A4 => DefaultPaper.A4,
        SheetsPaperSize.A5 => DefaultPaper.A5,
        _ => throw new ArgumentOutOfRangeException(
            nameof(options), options.DefaultPaper, $"{nameof(options.DefaultPaper)}: there is no such paper."),
    };

    private static (PageSelection Pages, string[]? Sheets, string[] Ranges) ReadSelection(SheetsConvertOptions options)
    {
        string[]? sheets = null;
        if (options.Sheets is not null)
        {
            sheets = Entries(options, options.Sheets, nameof(options.Sheets));
            if (sheets.Length == 0)
            {
                throw new ArgumentException(
                    $"{nameof(options.Sheets)} is an empty list. Leave it null to print every visible sheet.",
                    nameof(options));
            }

            if (options.ActiveSheetOnly)
            {
                throw new ArgumentException(
                    $"{nameof(options.Sheets)} and {nameof(options.ActiveSheetOnly)} each say which sheets to print. "
                    + "Set one of them.",
                    nameof(options));
            }
        }

        string[] ranges = Entries(options, options.PrintRanges, nameof(options.PrintRanges));
        foreach (string range in ranges)
        {
            if (!DefinedNameGrammar.TryParse(range, out _))
            {
                throw new ArgumentException(
                    $"{nameof(options.PrintRanges)} '{range}': write the name of the sheet and the cells, such as "
                    + "Summary!A1:H40, and the name in single quotes when it has a space.",
                    nameof(options));
            }
        }

        PageSelection? pages = PageSelection.All;
        if (options.Pages is not null && !PageSelection.TryParse(options.Pages, out pages, out string? why))
        {
            throw new ArgumentException($"{nameof(options.Pages)} '{options.Pages}': {why}.", nameof(options));
        }

        if (options.SplitSheets && !pages.IsAll)
        {
            throw new ArgumentException(
                $"{nameof(options.SplitSheets)} writes several documents, and {nameof(options.Pages)} selects pages of "
                + "one. Set one of them.",
                nameof(options));
        }

        return (pages, sheets, ranges);
    }

    private static void RequirePictures(SheetsConvertOptions options)
    {
        if (options.Dpi is < PngGeometry.MinimumDpi or > PngGeometry.MaximumDpi)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.Dpi,
                $"{nameof(options.Dpi)}: the range is {Number(PngGeometry.MinimumDpi)} to "
                + $"{Number(PngGeometry.MaximumDpi)}.");
        }

        if (string.IsNullOrEmpty(options.PngPattern))
        {
            throw new ArgumentException(
                $"{nameof(options.PngPattern)}: a file name cannot be empty.", nameof(options));
        }

        if (PngNamePattern.Check(options.PngPattern) is { } mistyped)
        {
            throw new ArgumentException(
                $"{nameof(options.PngPattern)} '{options.PngPattern}': {mistyped.Message}.", nameof(options));
        }
    }

    private static (RegionalProfile? Profile, string Culture) ReadRegion(SheetsConvertOptions options)
    {
        RegionalProfile? profile = null;
        if (options.RegionalProfile is not null
            && !RegionalProfiles.TryResolveStated(options.RegionalProfile, out profile, out string? why))
        {
            throw new ArgumentException(
                $"{nameof(options.RegionalProfile)} '{options.RegionalProfile}': {why.TrimEnd('.')}.", nameof(options));
        }

        string culture = options.Culture ?? profile?.Culture ?? ConvertOptions.DefaultCulture;
        return EngineCultures.IsSupported(culture)
            ? (profile, culture)
            : throw new ArgumentException(
                $"{(options.Culture is null ? nameof(options.RegionalProfile) : nameof(options.Culture))} '{culture}': "
                + $"the cultures are {string.Join(", ", EngineCultures.SupportedTags)}, spelled exactly like this.",
                nameof(options));
    }

    // The limits of the command line: the defaults, then the RENDLIO_ variables, then the two options. The variables
    // hold here too because the message of a limit names the one that raises it.
    private static ResourceLimits ReadLimits(SheetsConvertOptions options)
    {
        ResourceLimits limits;
        try
        {
            limits = ResourceLimits.FromProcessEnvironment();
        }
        catch (LimitOverrideException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }

        if (options.MaxMemoryMegabytes is { } megabytes)
        {
            if (megabytes <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options), megabytes, $"{nameof(options.MaxMemoryMegabytes)}: it has to be more than zero.");
            }

            limits = limits.WithMaxMemoryMegabytes(megabytes);
        }

        if (options.Timeout is { } timeout)
        {
            if (timeout <= TimeSpan.Zero
                || timeout.Ticks % TimeSpan.TicksPerSecond != 0
                || timeout.TotalSeconds > ResourceLimits.MaxTimeoutSeconds)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    timeout,
                    $"{nameof(options.Timeout)}: it has to be whole seconds, from 1 to "
                    + $"{Number(ResourceLimits.MaxTimeoutSeconds)}.");
            }

            limits = limits with { Timeout = timeout };
        }

        return limits;
    }

    // A copy, so that a list the caller changes later does not change a conversion that runs.
    private static string[] Entries(SheetsConvertOptions options, IReadOnlyList<string>? values, string property)
    {
        string[] copy = [.. values ?? throw new ArgumentException($"{property} is null.", nameof(options))];
        return Array.Exists(copy, string.IsNullOrEmpty)
            ? throw new ArgumentException($"{property} has an empty entry.", nameof(options))
            : copy;
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
