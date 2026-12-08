using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Samples;

/// <summary>
/// One run of the release-time gallery build: convert every public sample with the CLI the worker
/// image carries, lay the assets out, and write the two documents.
/// </summary>
/// <remarks>
/// <para><b>Determinism is the deliverable, not a side effect.</b> Two runs of this tool against
/// one binary produce byte-identical documents and byte-identical documents-under-conversion, and
/// the acceptance criterion says so. Everything that could make that untrue is closed here: the
/// sample order is <see cref="SampleSet.All"/>'s declaration order and never a directory listing;
/// C1 carries <c>--deterministic</c> (FS-00 §3 R4); the child's environment is scrubbed
/// (<see cref="CliRunner"/>); the documents are written through one pinned JSON writer
/// (<see cref="GalleryDocument"/>); and no clock, no random source and no culture-sensitive
/// formatting reaches any output. Nothing in the output is derived from where the tool ran.</para>
/// <para><b>The one exception, named rather than hidden.</b> The compatibility report is
/// <em>not</em> byte-identical between runs, and it cannot be: FS-09 makes <c>timings</c> a
/// wall-clock measurement and the schema makes it required. Rewriting it to a constant is not
/// available either — the report is served verbatim, and a report with invented timings would be a
/// lie told to every visitor. So the tool publishes what the CLI wrote and the lane's suite asserts
/// determinism over the report with <c>timings</c> excepted, which is exactly the shape of
/// promise the CLI contract can keep. Nothing else in the report varies.</para>
/// <para><b>Staged, then published.</b> Assets are built into a scratch directory beside the
/// destination and moved into place only once every sample has passed. A run that refuses leaves
/// no half-built gallery for a later step to upload — an absent sample is visible, a wrong one is
/// not.</para>
/// </remarks>
internal static class SampleGeneration
{
    /// <summary>The converted document, as FS-16 §5 step 3 names it.</summary>
    internal const string ResultFileName = "out.pdf";

    /// <summary>The compatibility report, as FS-16 §5 step 3 names it.</summary>
    internal const string ReportFileName = "report.json";

    /// <summary>What one run was asked to do.</summary>
    /// <param name="CliPath">Absolute path of the binary under test.</param>
    /// <param name="Kind">Which binary that is, and therefore whether the gallery is marked.</param>
    /// <param name="FixturesDirectory">Where the sample workbooks live.</param>
    /// <param name="SchemaPath">The FS-09 report schema.</param>
    /// <param name="OutputDirectory">Where the gallery is written.</param>
    /// <param name="AssetBase">
    /// The base the FS-16 §3.3 gallery's URLs are templated on, or <see langword="null"/> to write
    /// the host-free document only. See <see cref="Run"/>.
    /// </param>
    internal sealed record Request(
        string CliPath,
        CliKind Kind,
        string FixturesDirectory,
        string SchemaPath,
        string OutputDirectory,
        Uri? AssetBase);

    /// <summary>What one run produced.</summary>
    /// <param name="Entries">The gallery, in order.</param>
    /// <param name="DocumentPath">The host-free document.</param>
    /// <param name="GalleryPath">The FS-16 §3.3 gallery, or <see langword="null"/> when no base was given.</param>
    internal sealed record Outcome(
        IReadOnlyList<GalleryDocument.Entry> Entries,
        string DocumentPath,
        string? GalleryPath);

    /// <summary>Builds the gallery.</summary>
    /// <param name="request">What to build, and with what.</param>
    /// <param name="log">Where progress lines go.</param>
    /// <returns>What was produced.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="SampleGenerationException">Anything that makes the gallery unpublishable.</exception>
    internal static Outcome Run(Request request, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(log);

        if (!File.Exists(request.CliPath))
        {
            throw new SampleGenerationException(
                $"the binary under test is not at '{request.CliPath}'.");
        }

        RefuseUnsafeOutput(request);

        using JsonDocument schema = ReadSchema(request.SchemaPath);

        string staging = request.OutputDirectory + ".staging";
        Reset(staging);

        var entries = new List<GalleryDocument.Entry>(SampleSet.All.Count);
        foreach (SampleSet.Sample sample in SampleSet.All)
        {
            entries.Add(Convert(request, sample, schema.RootElement, staging, log));
        }

        GalleryDocument.WriteDocument(entries, Path.Combine(staging, GalleryDocument.DocumentFileName));
        if (request.AssetBase is not null)
        {
            GalleryDocument.WriteGallery(
                entries,
                request.AssetBase,
                Path.Combine(staging, GalleryDocument.GalleryFileName));
        }

        if (Directory.Exists(request.OutputDirectory))
        {
            Directory.Delete(request.OutputDirectory, recursive: true);
        }

        Directory.Move(staging, request.OutputDirectory);

        return new Outcome(
            entries,
            Path.Combine(request.OutputDirectory, GalleryDocument.DocumentFileName),
            request.AssetBase is null
                ? null
                : Path.Combine(request.OutputDirectory, GalleryDocument.GalleryFileName));
    }

    /// <summary>Converts one sample: C1 for the document and the report, C3 for the thumbnails.</summary>
    private static GalleryDocument.Entry Convert(
        Request request,
        SampleSet.Sample sample,
        JsonElement schema,
        string staging,
        TextWriter log)
    {
        string input = Path.Combine(request.FixturesDirectory, sample.FixtureFileName);
        if (!File.Exists(input))
        {
            throw new SampleGenerationException(
                $"the sample '{sample.Id}' names the workbook '{sample.FixtureFileName}', which is "
                + $"not in '{request.FixturesDirectory}'.");
        }

        string assets = Path.Combine(staging, sample.Id);
        Directory.CreateDirectory(assets);

        string result = Path.Combine(assets, ResultFileName);
        string report = Path.Combine(assets, ReportFileName);

        CliRunner.Result convert = CliRunner.Run(request.CliPath, Invocations.C1(input, result, report));
        var parsed = CompatReport.ReadAndAssertPublishable(report, schema, convert);

        // The marker cannot be dropped by accident. `--kind real` is a claim about the binary, and
        // the stub declares itself in the report's free-form options echo, so the claim is checked
        // rather than trusted: an unmarked gallery built from the stub is precisely the outcome
        // "never shown as real output on the public site before swap day" forbids.
        if (request.Kind == CliKind.Real && parsed.DeclaresStub)
        {
            throw new SampleGenerationException(
                $"--kind {CliKinds.RealName} was given, and '{report}' declares "
                + $"options.{CompatReport.StubOptionName}: the binary at '{request.CliPath}' is the "
                + "contract stub. A gallery built from it must carry the placeholder marking.");
        }

        if (!File.Exists(result))
        {
            throw new SampleGenerationException(
                $"'{convert.CommandLine}' exited "
                + $"{convert.ExitCode.ToString(CultureInfo.InvariantCulture)} and wrote no document.");
        }

        // C3 writes into a DIRECTORY, and the assets directory is the one the thumbnails belong in
        // — so the pattern's output lands beside out.pdf and report.json with nothing to move
        // afterwards. Run after C1 for the reason FS-16 §5 orders them that way: thumbnails follow
        // a successful convert — and for a second reason since RE-1037: the selection is clamped to
        // the page count that run reported, because FS-10 OPEN-10 refuses one that overruns the
        // document. Unclamped, every one-page sample in this gallery — `timesheet-wide.xlsx` among
        // them — exited 3 here and produced no thumb-1.png to publish.
        CliRunner.Result thumbnails = CliRunner.Run(
            request.CliPath,
            Invocations.C3(input, assets, Invocations.ThumbnailPages(parsed.Pages)));
        if (thumbnails.ExitCode > 1)
        {
            throw new SampleGenerationException(
                $"'{thumbnails.CommandLine}' exited "
                + $"{thumbnails.ExitCode.ToString(CultureInfo.InvariantCulture)}."
                + (thumbnails.StdErr.Length == 0 ? string.Empty : Environment.NewLine + thumbnails.StdErr));
        }

        string[] written =
        [
            .. Directory.EnumerateFiles(assets, "thumb-*.png")
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        if (written.Length == 0)
        {
            throw new SampleGenerationException(
                $"'{thumbnails.CommandLine}' wrote no thumbnail. C3 selects the first "
                + $"{Invocations.ThumbnailPageLimit.ToString(CultureInfo.InvariantCulture)} pages of "
                + $"a document this run reported {parsed.Pages.ToString(CultureInfo.InvariantCulture)} "
                + "pages for, so every page it named exists and at least one is due.");
        }

        log.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{sample.Id}: exit {convert.ExitCode}, status {parsed.Status}, {written.Length} thumbnail(s)"));

        string description = request.Kind == CliKind.Stub
            ? GalleryDocument.PlaceholderMarker + sample.Description
            : sample.Description;

        return new GalleryDocument.Entry(
            sample.Id,
            sample.Title,
            description,
            AssetPath(sample.Id, written[0]),
            AssetPath(sample.Id, ResultFileName),
            AssetPath(sample.Id, ReportFileName));
    }

    /// <summary>
    /// One asset's path relative to the samples container, forward-slashed on every platform: it
    /// becomes a URL, and <c>Path.Combine</c> would put a backslash in it on Windows.
    /// </summary>
    /// <remarks>
    /// The output directory IS the container's content root — the two documents sit at the top of
    /// it and each sample's assets in a directory named for its id — so a path here is exactly what
    /// resolves against <c>PLAY_SAMPLES_BASE_URL</c>, and the upload leg is "copy this tree into
    /// the container". That is also why the paths carry no <c>samples/</c> segment of their own:
    /// the configured base already names the container.
    /// </remarks>
    private static string AssetPath(string id, string fileName) => id + "/" + fileName;

    private static JsonDocument ReadSchema(string path)
    {
        if (!File.Exists(path))
        {
            throw new SampleGenerationException($"the FS-09 report schema is not at '{path}'.");
        }

        try
        {
            return JsonDocument.Parse(File.ReadAllBytes(path));
        }
        catch (JsonException exception)
        {
            throw new SampleGenerationException($"'{path}' is not valid JSON", exception);
        }
    }

    /// <summary>
    /// Refuses an output directory the run must not replace.
    /// </summary>
    /// <remarks>
    /// <para>A run <b>deletes</b> the output directory before moving the staged tree into place, so
    /// the only mistake this tool can make that is not recoverable is being pointed at the wrong
    /// directory. Three shapes are refused, and each of them is a plausible typo rather than a
    /// hypothetical: a filesystem root (<c>--out /</c>), the working directory or one of its
    /// ancestors (<c>--out .</c> from a checkout, which is a recursive delete of the checkout), and
    /// anything containing the fixtures this run reads (<c>--out .</c> from the repository root,
    /// which would delete its own inputs).</para>
    /// <para>Compared case-INSENSITIVELY on both platforms, which is deliberate. Windows paths are
    /// case-insensitive and Linux paths are not, so an ordinal comparison would make the guard
    /// weaker on one of them — and for a guard in front of a recursive delete the safe direction is
    /// the one that refuses more. Two Linux directories differing only in case are a refusal that
    /// names its own reason, which is a far better outcome than the one this exists to prevent.
    /// </para>
    /// </remarks>
    private static void RefuseUnsafeOutput(Request request)
    {
        string output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.OutputDirectory));

        if (Directory.GetParent(output) is null)
        {
            throw new SampleGenerationException(
                $"'{output}' is a filesystem root; --out names a directory this run replaces.");
        }

        // EVERY matching reason, not the first. A checkout root is both the working directory's
        // ancestor and the fixtures' ancestor, and stopping at whichever check happened to come
        // first would report half of why the answer is no.
        string[] reasons =
        [
            .. new[]
            {
                (Path: Directory.GetCurrentDirectory(), What: "the working directory"),
                (Path: request.FixturesDirectory, What: "the fixtures this run reads"),
            }
                .Where(candidate => Contains(output, candidate.Path))
                .Select(candidate => $"{candidate.What} ('{Path.GetFullPath(candidate.Path)}')"),
        ];

        if (reasons.Length > 0)
        {
            throw new SampleGenerationException(
                $"'{output}' is, or contains, {string.Join(" and ", reasons)}; --out names a "
                + "directory this run DELETES and replaces. Point it somewhere of its own, such as "
                + "an artifacts directory.");
        }
    }

    /// <summary>Whether <paramref name="directory"/> is <paramref name="candidate"/> or an ancestor of it.</summary>
    private static bool Contains(string directory, string candidate)
    {
        string other = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));

        return string.Equals(directory, other, StringComparison.OrdinalIgnoreCase)
            || other.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>An empty directory at <paramref name="path"/>, whatever was there before.</summary>
    private static void Reset(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
    }
}
