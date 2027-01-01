using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// One run of FS-06 §1's resolver, with the report it wrote — so an assertion can name a warning,
/// a substitution row and a feature entry in the same place the FS states them.
/// </summary>
internal sealed class ResolverRun
{
    private readonly ReportBuilder _builder;

    internal ResolverRun(FontResolverOptions options)
    {
        _builder = new ReportBuilder(TextWarnings.Messages);
        Resolver = new FontResolver(options, _builder);
    }

    /// <summary>The resolver under test.</summary>
    internal FontResolver Resolver { get; }

    /// <summary>
    /// The accumulator behind <see cref="Report"/>, so a second stage of the same run — FS-06 §6's
    /// shaper — records into the very same one the resolver does.
    /// </summary>
    internal ReportBuilder Builder => _builder;

    /// <summary>
    /// The report as it stands now. Diagnose mode, so nothing is filtered out — the convert-mode
    /// filter drops <c>rendered</c> entries (FS-09 §3) and a test that could not see one would be
    /// asserting the filter rather than the pipeline.
    /// </summary>
    internal CompatibilityReport Report => _builder.Build(new ReportEnvelope(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(EmptySha256, 0, "input.xlsx"),
        new JsonObject(),
        ReportMode.Diagnose,
        0,
        FormulaReport.None,
        Timings.Zero));

    /// <summary>SHA-256 of the empty byte string — these runs read no workbook.</summary>
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>Resolves one request at <see cref="TestLocations.Cell"/>.</summary>
    /// <param name="family">The family to ask for.</param>
    /// <param name="bold">Whether to ask for bold.</param>
    /// <param name="italic">Whether to ask for italic.</param>
    /// <returns>The resolved font.</returns>
    internal ResolvedFont Resolve(string family, bool bold = false, bool italic = false) =>
        Resolver.Resolve(new FontKey(family, bold, italic), TestLocations.Cell);

    /// <summary>What draws characters the requested font does not have, taken as one cluster (FS-06 §6.4).</summary>
    /// <param name="key">The request.</param>
    /// <param name="codePoints">The characters.</param>
    /// <returns>The font.</returns>
    internal ResolvedFont Fallback(FontKey key, params int[] codePoints)
    {
        FontResolver.FallbackRun run =
            Resolver.ResolveScriptFallback(key, [codePoints], TestLocations.Cell).ShouldHaveSingleItem();
        run.Clusters.ShouldBe(1);
        return run.Font;
    }

    /// <summary>Every warning of one code, in report order.</summary>
    /// <param name="code">The warning code.</param>
    /// <returns>The warnings.</returns>
    internal IReadOnlyList<ReportWarning> Warnings(string code) =>
        [.. Report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];

    /// <summary>The one feature entry for an id and status, or null.</summary>
    /// <param name="featureId">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    internal FeatureEntry? Feature(string featureId, FeatureStatus status) =>
        Report.Features.SingleOrDefault(entry =>
            string.Equals(entry.Id, featureId, StringComparison.Ordinal) && entry.Status == status);

    /// <summary>
    /// Every feature entry as an (id, status) pair, in report order — so a test can say what the
    /// whole <c>features[]</c> block is rather than only what is in it.
    /// </summary>
    internal IReadOnlyList<(string Id, FeatureStatus Status)> FeatureEntries =>
        [.. Report.Features.Select(entry => (entry.Id, entry.Status))];
}

/// <summary>
/// One run of FS-06 §6's shaping pipeline over FS-06 §1's resolver, sharing one
/// <see cref="ReportBuilder"/> — so an assertion can name a shaped glyph, the W5003 the hop that
/// produced it raised, and the <c>fonts.missing[]</c> row beside it, all from one place.
/// </summary>
/// <remarks>
/// Disposable because <see cref="TextShaper"/> is: it holds one open HarfBuzz face per
/// <c>IrFontId</c>, and a suite that leaked them would leak unmanaged memory per test.
/// </remarks>
internal sealed class ShaperRun : IDisposable
{
    private readonly ResolverRun _run;

    internal ShaperRun(FontResolverOptions options, Action? checkpoint = null)
    {
        _run = new ResolverRun(options);
        Shaper = new TextShaper(_run.Resolver, _run.Builder) { Checkpoint = checkpoint };
        Decorator = new TextDecorator(_run.Builder);
    }

    /// <summary>The shaper under test.</summary>
    internal TextShaper Shaper { get; }

    /// <summary>
    /// FS-06 §8's stage over the same run, sharing the one <see cref="ReportBuilder"/> — so an
    /// assertion can name a decoration rect, the run it decorates and the <c>F-TXT-underline</c>
    /// entry beside it, all from one place.
    /// </summary>
    /// <remarks>
    /// One per run, like the shaper, because <see cref="TextDecorator"/> memoises FS-06 §5's metrics
    /// per <c>IrFontId</c> and a second one would restart the memo. Created eagerly rather than
    /// lazily: it owns no unmanaged memory, so a suite that never touches it pays a dictionary.
    /// </remarks>
    internal TextDecorator Decorator { get; }

    /// <summary>The resolver it shares with the rest of the run.</summary>
    internal FontResolver Resolver => _run.Resolver;

    /// <summary>
    /// The accumulator behind <see cref="Report"/>, so a third stage of the same run — FS-06 §11's
    /// subsetter — records into the very same one the resolver and the shaper do.
    /// </summary>
    internal ReportBuilder Builder => _run.Builder;

    /// <summary>The report as it stands now, in Diagnose mode.</summary>
    internal CompatibilityReport Report => _run.Report;

    /// <summary>Every feature entry as an (id, status) pair, in report order.</summary>
    internal IReadOnlyList<(string Id, FeatureStatus Status)> FeatureEntries => _run.FeatureEntries;

    /// <summary>Shapes one visual line segment at <see cref="TestLocations.Cell"/>.</summary>
    /// <param name="runs">The styled runs.</param>
    /// <returns>The shaped segment.</returns>
    internal ShapedLine Shape(params StyledRun[] runs) => Shaper.Shape(runs, TestLocations.Cell);

    /// <summary>Shapes one styled run of text in a family, at 11 pt.</summary>
    /// <param name="text">The text.</param>
    /// <param name="family">The family to request.</param>
    /// <returns>The shaped segment.</returns>
    internal ShapedLine ShapeText(string text, string family = ShapedRuns.BundledFamily) =>
        Shape(ShapedRuns.Of(text, family));

    /// <summary>
    /// Stacks one cell's text vertically at <see cref="TestLocations.Cell"/> — FS-06 §9.
    /// </summary>
    /// <remarks>
    /// The origin defaults to the fixture's own two numbers so that a unit assertion and the
    /// fixture's golden are talking about the same stack, and the colour and size are
    /// <see cref="ShapedRuns"/>' for the same reason its horizontal runs use them.
    /// </remarks>
    /// <param name="text">The cell's text, as stored.</param>
    /// <param name="family">The family to request.</param>
    /// <param name="sizePt">The em size the cell asks for.</param>
    /// <param name="origin">FS-06 §9's stack top and stack axis.</param>
    /// <returns>The shaped stack.</returns>
    internal ShapedVerticalText ShapeVertical(
        string text,
        string family = ShapedRuns.BundledFamily,
        double sizePt = ShapedRuns.SizePt,
        VerticalStackOrigin? origin = null) =>
        Shaper.ShapeVertical(
            text,
            new FontKey(family, Bold: false, Italic: false),
            sizePt,
            ShapedRuns.Rgba,
            origin ?? ShapedRuns.StackOrigin,
            TestLocations.Cell);

    /// <summary>Every warning of one code, in report order.</summary>
    /// <param name="code">The warning code.</param>
    /// <returns>The warnings.</returns>
    internal IReadOnlyList<ReportWarning> Warnings(string code) => _run.Warnings(code);

    /// <summary>The one feature entry for an id and status, or null.</summary>
    /// <param name="featureId">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    internal FeatureEntry? Feature(string featureId, FeatureStatus status) => _run.Feature(featureId, status);

    /// <inheritdoc/>
    public void Dispose() => Shaper.Dispose();
}

/// <summary>The styled runs these suites hand the shaper, standing in for FS-02's rich text.</summary>
internal static class ShapedRuns
{
    /// <summary>The bundled family FS-06 §2 ships and §6's suites shape with.</summary>
    internal const string BundledFamily = "Carlito";

    /// <summary>
    /// A family nothing in this project carries and no vendor ships, so FS-06 §1 can only answer it
    /// at step 6 — which is what makes it genuinely missing rather than merely substituted for one
    /// cluster range.
    /// </summary>
    internal const string AbsentFamily = "Rendlio Absent Family";

    /// <summary>The size every run in these suites is shaped at.</summary>
    internal const double SizePt = 11.0;

    /// <summary>
    /// The colour every run carries — an arbitrary opaque one, distinctive enough that an op
    /// carrying a default instead of the run's would be visible in a golden.
    /// </summary>
    internal const uint Rgba = 0x1A2B3CFFu;

    /// <summary>
    /// The FS-06 §9 stack origin these suites stack at — the fixture's own two numbers, so a unit
    /// assertion and <c>spec/fixtures/TXT/vertical-255</c>'s golden describe one stack.
    /// </summary>
    internal static VerticalStackOrigin StackOrigin { get; } =
        new(TextFixtures.VerticalStackTopPt, TextFixtures.VerticalAxisXPt);

    /// <summary>One styled run.</summary>
    /// <param name="text">The text, as a workbook would store it.</param>
    /// <param name="family">The family to request.</param>
    /// <param name="sizePt">The em size the run asks for — never the reduced one (FS-06 §7).</param>
    /// <param name="bold">Whether to ask for bold.</param>
    /// <param name="vertAlign">What the run's <c>vertAlign</c> says (FS-01 §5, §6.4).</param>
    /// <returns>The run.</returns>
    internal static StyledRun Of(
        string text,
        string family = BundledFamily,
        double sizePt = SizePt,
        bool bold = false,
        VertAlignKind vertAlign = VertAlignKind.Baseline) =>
        new(text, new FontKey(family, bold, Italic: false), sizePt, Rgba, vertAlign);

    /// <summary>The styled runs one of FS-06 §7's fixture cells declares.</summary>
    /// <remarks>
    /// The fixture's own declaration, turned into shaping input — so the committed workbook and the
    /// runs the assertions shape come from one place and cannot describe different text. FS-01 §6 is
    /// what will read the workbook and produce these for real; until it is merged this is the seam.
    /// </remarks>
    /// <param name="cell">One of <c>TextFixtures.VertAlignCells</c>.</param>
    /// <returns>The runs, in the cell's own order.</returns>
    internal static StyledRun[] OfCell(IReadOnlyList<FixtureRichRun> cell) =>
        [.. cell.Select(static rich => Of(rich.Text, sizePt: rich.SizePt, vertAlign: rich.VertAlign))];

    /// <summary>
    /// What FS-06 §8 is to draw over one of those cells: the <c>u</c> and <c>strike</c> the same
    /// declaration states, index-aligned with <see cref="OfCell"/>'s runs.
    /// </summary>
    /// <remarks>
    /// A second projection of one declaration rather than a second declaration, for the reason
    /// <see cref="OfCell"/> is one: the committed workbook, the runs the assertions shape and the
    /// decorations they expect all come from <c>TextFixtures.UnderlineCells</c>, so no two of the
    /// three can come to describe different cells. FS-01 §5 is what will produce the pair for real
    /// once its rich-text reader is wired to this front; until then this is the seam.
    /// </remarks>
    /// <param name="cell">One of <c>TextFixtures.UnderlineCells</c>.</param>
    /// <returns>The decorations, in the cell's own order.</returns>
    internal static RunDecoration[] DecorationsOfCell(IReadOnlyList<FixtureRichRun> cell) =>
        [.. cell.Select(static rich => new RunDecoration(rich.Underline, rich.Strike))];
}

/// <summary>The <c>features[]</c> shapes the faithful paths of FS-06 §1 produce.</summary>
internal static class FaithfulEntries
{
    /// <summary>What a step-1 hit records: the pipeline ran, and the fonts directory answered.</summary>
    internal static IReadOnlyList<(string Id, FeatureStatus Status)> UserDirectory { get; } =
    [
        (Features.F_TXT_FontsDir, FeatureStatus.Rendered),
        (Features.F_TXT_Resolution, FeatureStatus.Rendered),
    ];

    /// <summary>What a step-2 hit records.</summary>
    internal static IReadOnlyList<(string Id, FeatureStatus Status)> SystemFonts { get; } =
    [
        (Features.F_TXT_Resolution, FeatureStatus.Rendered),
        (Features.F_TXT_SystemFonts, FeatureStatus.Rendered),
    ];

    /// <summary>
    /// What a step-3 hit records — the pipeline and nothing else. <c>F-TXT-bundled</c> belongs to
    /// FS-06 §2's own change, which owns that registry line and its fixture.
    /// </summary>
    internal static IReadOnlyList<(string Id, FeatureStatus Status)> Bundled { get; } =
    [
        (Features.F_TXT_Resolution, FeatureStatus.Rendered),
    ];
}

/// <summary>The locations these suites hand the resolver, standing in for FS-03's per-cell ones.</summary>
internal static class TestLocations
{
    /// <summary>The cell every resolution in these suites is attributed to.</summary>
    internal static ReportLocation Cell { get; } = ReportLocation.ForCell("Fonts", "A1");

    /// <summary>A second cell, for the assertions that count locations.</summary>
    internal static ReportLocation OtherCell { get; } = ReportLocation.ForCell("Fonts", "A2");
}

/// <summary>
/// A directory of font files that exists for the length of one test.
/// </summary>
/// <remarks>
/// Under the process's temp directory with a fresh name per instance, because these suites run
/// beside other runs' on the same machine and a predictable path is a path two runs can fight
/// over. Deleted in <see cref="Dispose"/>, recursively, so a failing assertion does not leave the
/// next run a directory of stale faces.
/// </remarks>
internal sealed class TempFontDirectory : IDisposable
{
    private TempFontDirectory(string path)
    {
        Path = path;
    }

    /// <summary>The directory's absolute path.</summary>
    internal string Path { get; }

    /// <summary>Creates an empty directory.</summary>
    /// <returns>The directory.</returns>
    internal static TempFontDirectory Create()
    {
        string path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "rendlio-fonts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return new TempFontDirectory(path);
    }

    /// <summary>Writes one file into the directory.</summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>This directory, so writes can be chained.</returns>
    internal TempFontDirectory With(string fileName, byte[] bytes)
    {
        File.WriteAllBytes(System.IO.Path.Combine(Path, fileName), bytes);
        return this;
    }

    /// <summary>Writes one synthetic face into the directory under its own file name.</summary>
    /// <param name="face">The face.</param>
    /// <returns>This directory, so writes can be chained.</returns>
    internal TempFontDirectory With(FixtureFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return With(face.FileName, TextFixtures.Font(face));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A file handle another process holds is not this test's failure to report.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>
/// A platform font set that is whatever the test says it is — FS-06 §1 step 2's seam, standing in
/// for <see cref="SkiaSystemFontSource"/>.
/// </summary>
/// <remarks>
/// No suite in this project may reach the host's real font set: FS-06 §1 turns step 2 off by
/// default precisely because that set is machine state, and a test that read it would assert
/// against whatever fonts the machine running it happens to have.
/// </remarks>
internal sealed class FakeSystemFontSource : ISystemFontSource
{
    private readonly List<FontFileHandle> _handles = [];

    /// <summary>How many times <see cref="Enumerate"/> has been called.</summary>
    internal int Enumerations { get; private set; }

    /// <summary>Adds one synthetic face to the set.</summary>
    /// <param name="face">The face.</param>
    /// <returns>This source, so faces can be chained.</returns>
    internal FakeSystemFontSource With(FixtureFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        byte[] bytes = TextFixtures.Font(face);
        _handles.Add(new FontFileHandle(face.FileName, () => bytes));
        return this;
    }

    /// <summary>Adds one handle over bytes the test wrote, under a name the test chose.</summary>
    /// <remarks>
    /// For the assertions whose subject is the order the resolver reads a source in: the name is
    /// what FS-06 §1 step 1's sort keys on, and here it is a string this suite wrote rather than
    /// one a filesystem made of it.
    /// </remarks>
    /// <param name="name">The handle's name.</param>
    /// <param name="bytes">The font file.</param>
    /// <returns>This source, so faces can be chained.</returns>
    internal FakeSystemFontSource WithBytes(string name, byte[] bytes)
    {
        _handles.Add(new FontFileHandle(name, () => bytes));
        return this;
    }

    /// <summary>Adds one handle whose read throws, as a platform face the host cannot open.</summary>
    /// <param name="name">The handle's name.</param>
    /// <returns>This source, so faces can be chained.</returns>
    internal FakeSystemFontSource WithUnreadable(string name)
    {
        _handles.Add(new FontFileHandle(name, static () => throw new IOException("unreadable")));
        return this;
    }

    /// <summary>
    /// Adds one handle that opens to no bytes — what <see cref="SkiaSystemFontSource"/> answers for
    /// a face the platform lists but will not open.
    /// </summary>
    /// <remarks>
    /// The other shape of step 2's failure, and the one the real source actually produces:
    /// <c>SkiaSystemFontSource.Read</c> returns an empty array rather than throwing when
    /// <c>CreateTypeface</c> or <c>OpenStream</c> declines, so an empty file is the resolver's
    /// side of that contract and not a hypothetical.
    /// </remarks>
    /// <param name="name">The handle's name.</param>
    /// <returns>This source, so faces can be chained.</returns>
    internal FakeSystemFontSource WithNoBytes(string name)
    {
        _handles.Add(new FontFileHandle(name, static () => []));
        return this;
    }

    /// <inheritdoc/>
    public IReadOnlyList<FontFileHandle> Enumerate()
    {
        Enumerations++;
        return [.. _handles];
    }
}

/// <summary>An FS-06 §3 table with rows a test supplies — the step-4 seam, filled.</summary>
internal sealed class FakeMetricSubstitutionTable : IMetricSubstitutionTable
{
    private readonly Dictionary<string, MetricSubstitution> _rows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds one row.</summary>
    /// <param name="requested">The requested family.</param>
    /// <param name="used">The family to use instead.</param>
    /// <param name="reason">Why.</param>
    /// <returns>This table, so rows can be chained.</returns>
    internal FakeMetricSubstitutionTable With(string requested, string used, FontSubstitutionReason reason)
    {
        _rows[requested] = new MetricSubstitution(used, reason);
        return this;
    }

    /// <inheritdoc/>
    public MetricSubstitution? Map(string requestedFamily) =>
        _rows.TryGetValue(requestedFamily, out MetricSubstitution? row) ? row : null;
}

/// <summary>The option shapes these suites start from.</summary>
internal static class TestOptions
{
    /// <summary>
    /// The default conversion: no fonts directory, no system fonts, FS-06 §3's table, no sandbox.
    /// </summary>
    /// <remarks>
    /// <see cref="EmptySystemFontSource"/> rather than the default
    /// <see cref="SkiaSystemFontSource"/>, so that a test which sets
    /// <see cref="FontResolverOptions.UseSystemFonts"/> and forgets the seam reads an empty set
    /// instead of the host's.
    /// </remarks>
    internal static FontResolverOptions Default { get; } = new()
    {
        SystemFonts = EmptySystemFontSource.Instance,
    };

    /// <summary>The default conversion with one fonts directory.</summary>
    /// <param name="directory">The directory to scan.</param>
    /// <returns>The options.</returns>
    internal static FontResolverOptions WithFontsDirectory(string directory) =>
        Default with { FontDirectories = [directory] };

    /// <summary>The default conversion under <c>RENDLIO_SANDBOX=1</c>.</summary>
    /// <returns>The options.</returns>
    internal static FontResolverOptions Sandboxed() => Default with { Sandbox = SandboxPolicy.On };
}

/// <summary>
/// Runs a body under a named culture and puts the ambient one back.
/// </summary>
/// <remarks>
/// <para>
/// FS-00 §3 R4 makes the output a function of the input bytes and the options alone, so every
/// suite in this project that has an output worth pinning has a culture case, and they all need
/// the same three lines. Here rather than beside one of them because two suites now use it:
/// <c>FontResolutionCultureTests</c> for FS-06 §1's resolution and
/// <c>ShapingCultureTests</c> for FS-06 §6's shaping. The former still carries its own copy from
/// before this one existed; folding it in is a tidy-up for whichever change next touches that
/// file, not a reason to touch it here.
/// </para>
/// <para>
/// This project sets <c>InvariantGlobalization=false</c> (see the csproj) precisely so a named
/// culture is a real culture; under the repo-wide default every name would collapse to the
/// invariant one and the assertions would pass without testing anything.
/// </para>
/// </remarks>
internal static class TestCultures
{
    /// <summary>
    /// A culture whose decimal separator is a comma, so a number formatted through the ambient
    /// culture reads differently from one formatted invariantly.
    /// </summary>
    internal const string CommaDecimal = "de-DE";

    /// <summary>
    /// The culture with two i's, where a culture-aware case fold maps <c>I</c> to the dotless
    /// <c>i</c> rather than to the ASCII one.
    /// </summary>
    internal const string TurkishI = "tr-TR";

    /// <summary>Runs <paramref name="body"/> under one culture.</summary>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">What to run.</param>
    internal static void In(string culture, Action body) =>
        In(culture, () =>
        {
            body();
            return 0;
        });

    /// <summary>Runs <paramref name="body"/> under one culture and returns what it produced.</summary>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// leaked assignment would follow whichever test the runner put on this thread next —
    /// restored in a <c>finally</c> for that reason and not for the assertion's.
    /// </remarks>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">What to run.</param>
    /// <returns>The body's result.</returns>
    internal static T In<T>(string culture, Func<T> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
