using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// FS-13 §3 step 4's second region source: probe regions supplied as committed fixture data.
/// </summary>
/// <remarks>
/// <para><strong>Why this source exists at all.</strong> Step 4 derives chart frames and CF ranges
/// from the workbook, and FS-13 §Fixtures says the HARNESS tree's "inputs are prepared PDF pairs …
/// not workbooks". There is therefore no workbook for row 10 to be probed from, and the row's whole
/// subject is a CF probe region — so the region arrives as data, through the same seam the workbook
/// source will use. <c>spec/fixtures/HARNESS/README.md</c> §4 documents the file, and
/// <c>HarnessFixtureManifestTests</c> pins the one committed instance of it field by field.</para>
/// <para><strong>It is an injection seam, not a substitute.</strong> Nothing about deriving a region
/// from <c>conditionalFormatting/@sqref</c> is settled by this reader; the shape it produces is the
/// same <see cref="ProbeRegion"/> the workbook source will produce, which is the whole point of
/// putting both behind <see cref="IRegionSource"/>.</para>
/// <para><strong>A file that will not read is unavailable, not empty.</strong> Every refusal below
/// carries the reason into an <c>HRN013</c>: a fixture whose region file was renamed, or whose
/// schema moved under it, would otherwise measure nothing and report a clean run.</para>
/// </remarks>
internal sealed class FixtureRegionFile : IRegionSource
{
    /// <summary>The name this source records itself under.</summary>
    internal const string SourceName = "fixture-regions";

    /// <summary>The schema version the tree README documents.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>The units string the file has to declare, verbatim.</summary>
    /// <remarks>
    /// Read and checked rather than assumed. The file states its own coordinate system in prose and
    /// this reader believes points on a top-left origin; a file that said something else and was
    /// read anyway would put every region on the wrong half of the page, and a PDF's own origin is
    /// the bottom left, so the mistake is one flip away at all times.
    /// </remarks>
    internal const string Units = "points, top-left origin, relative to the page media box";

    /// <summary>The <c>kind</c> spelling for a conditional-formatting range.</summary>
    internal const string CfKind = "cf";

    /// <summary>The <c>kind</c> spelling for a chart frame.</summary>
    internal const string ChartKind = "chart";

    private readonly string path;

    /// <summary>Reads probe regions from one committed file.</summary>
    /// <param name="path">The file's path; it need not exist.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal FixtureRegionFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        this.path = path;
    }

    /// <inheritdoc/>
    public string Name => SourceName;

    /// <inheritdoc/>
    public RegionSourceOutcome Collect(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (!File.Exists(path))
        {
            return RegionSourceOutcome.Unavailable("no region file at " + Describe(path));
        }

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(File.ReadAllBytes(path));
        }
        catch (JsonException exception)
        {
            return RegionSourceOutcome.Unavailable(
                Describe(path) + " is not JSON: " + exception.Message);
        }

        using (parsed)
        {
            JsonElement root = parsed.RootElement;

            if (!root.TryGetProperty("schemaVersion", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number
                || version.GetInt32() != SchemaVersion)
            {
                return RegionSourceOutcome.Unavailable(
                    Describe(path) + " does not declare schemaVersion "
                        + SchemaVersion.ToString(CultureInfo.InvariantCulture));
            }

            if (!root.TryGetProperty("units", out JsonElement units)
                || !string.Equals(units.GetString(), Units, StringComparison.Ordinal))
            {
                return RegionSourceOutcome.Unavailable(
                    Describe(path) + " declares units this reader does not read; it reads '"
                        + Units + "'");
            }

            if (!root.TryGetProperty("regions", out JsonElement declared)
                || declared.ValueKind != JsonValueKind.Array)
            {
                return RegionSourceOutcome.Unavailable(Describe(path) + " declares no regions array");
            }

            List<ProbeRegion> regions = [];
            int index = 0;
            foreach (JsonElement region in declared.EnumerateArray())
            {
                ct.ThrowIfCancellationRequested();

                string where = Describe(path) + " region "
                    + index.ToString(CultureInfo.InvariantCulture);
                index++;

                if (!Kind(region, out RegionKind kind))
                {
                    return RegionSourceOutcome.Unavailable(
                        where + " has no kind of '" + CfKind + "' or '" + ChartKind + "'");
                }

                if (!Number(region, "page", out double page)
                    || page < 1
                    || page != Math.Floor(page))
                {
                    return RegionSourceOutcome.Unavailable(where + " has no 1-based page");
                }

                if (!Number(region, "leftPt", out double left)
                    || !Number(region, "topPt", out double top)
                    || !Number(region, "widthPt", out double width)
                    || !Number(region, "heightPt", out double height))
                {
                    return RegionSourceOutcome.Unavailable(
                        where + " does not state leftPt, topPt, widthPt and heightPt");
                }

                regions.Add(new ProbeRegion(
                    (int)page,
                    kind,
                    new RectPt(left, top, width, height),
                    SourceName));
            }

            return RegionSourceOutcome.Found(regions);
        }
    }

    /// <summary>Reads a region's <c>kind</c>.</summary>
    /// <param name="region">The region object.</param>
    /// <param name="kind">The kind it names.</param>
    /// <returns><see langword="true"/> when it names one of the two.</returns>
    private static bool Kind(JsonElement region, out RegionKind kind)
    {
        kind = RegionKind.Cf;

        if (region.ValueKind != JsonValueKind.Object
            || !region.TryGetProperty("kind", out JsonElement declared))
        {
            return false;
        }

        switch (declared.GetString())
        {
            case CfKind:
                kind = RegionKind.Cf;
                return true;
            case ChartKind:
                kind = RegionKind.Chart;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Reads a numeric field.</summary>
    /// <param name="region">The region object.</param>
    /// <param name="name">The field's name.</param>
    /// <param name="value">Its value.</param>
    /// <returns><see langword="true"/> when the field is present and numeric.</returns>
    private static bool Number(JsonElement region, string name, out double value)
    {
        value = 0.0;

        if (!region.TryGetProperty(name, out JsonElement field)
            || field.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        value = field.GetDouble();
        return true;
    }

    /// <summary>A path as the repo names it, where it is under the repo.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The name to print in a diagnostic.</returns>
    private static string Describe(string path)
    {
        string full = Path.GetFullPath(path);

        return full.StartsWith(HarnessRepoPaths.Root, StringComparison.Ordinal)
            ? HarnessRepoPaths.Relative(full)
            : full;
    }
}
