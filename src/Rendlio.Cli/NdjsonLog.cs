using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's <c>--log-json</c>: "stderr as NDJSON events (for the playground worker)" — one JSON
/// object per line, nothing else on the stream.
/// </summary>
/// <remarks>
/// <para>
/// <b>It is a <see cref="TextWriter"/> and not an emitter beside one, deliberately.</b> §2's row
/// makes the claim about <em>stderr</em> rather than about the summary, so a single human line
/// escaping from a refusal path would break the promise for the whole run — and this binary refuses
/// from a dozen places, each of which writes prose. Wrapping the stream instead of visiting those
/// call sites makes the guarantee structural: whatever is written arrives as
/// <c>{"event":"message","text":…}</c> because there is no other way out. The structured events
/// below are written through <see cref="Emit"/>, which is the same stream with the framing already
/// applied.
/// </para>
/// <para>
/// <b>The stream is ASCII whatever the console is.</b> <see cref="JavaScriptEncoder.Default"/>
/// escapes every non-ASCII character as <c>\uXXXX</c>, so an event carrying a sheet
/// name or one of the FS's em dashes survives the Windows OEM code page that RE-281 measured
/// mangling <c>→</c> — and survives it losslessly, where <see cref="AsciiWriter"/> folds. That is
/// the right way round: this stream is machine-read and keeps the bytes, the human summary is
/// read on a terminal and keeps its legibility. It is also why <see cref="AsciiWriter"/> is not
/// wrapped around this one.
/// </para>
/// <para>
/// <b>The event set is a documented fallback, not an FS contract.</b> §2's row names the consumer
/// and stops; it states no schema, no event names and no fields. FS-10 <b>OPEN-13</b> carries the
/// question and this shape is what ships meanwhile: four kinds — <c>start</c>, <c>feature</c>,
/// <c>warning</c>, <c>result</c> — plus <c>message</c> for anything written as prose. Every field
/// is a value the FS-09 report already carries under the report's own key spelling, so the stream
/// says nothing the report does not (FS-09 §7) and a field added later is additive.
/// </para>
/// </remarks>
internal sealed class NdjsonLog : TextWriter
{
    /// <summary>The key every event carries first.</summary>
    internal const string EventKey = "event";

    /// <summary>The kind an incidental prose line arrives as.</summary>
    internal const string MessageEvent = "message";

    /// <summary>The kind that opens a run.</summary>
    internal const string StartEvent = "start";

    /// <summary>The kind carrying one FS-09 §2 feature entry.</summary>
    internal const string FeatureEvent = "feature";

    /// <summary>The kind carrying one FS-09 §2 warning.</summary>
    internal const string WarningEvent = "warning";

    /// <summary>The terminal kind, which replaces the FS-10 §6 summary block.</summary>
    internal const string ResultEvent = "result";

    // Named rather than inherited, for the reason VersionBanner names the same pair: NDJSON is
    // one object per line, so indentation would break the framing outright, and
    // JavaScriptEncoder.Default escapes every non-ASCII character as \uXXXX — which is what keeps
    // this stream readable through the Windows OEM code page RE-281 measured.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.Default,
    };

    private readonly TextWriter _inner;
    private readonly StringBuilder _pending = new();

    /// <summary>Wraps a stream.</summary>
    /// <param name="inner">Where the events go. Not disposed by this writer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is null.</exception>
    internal NdjsonLog(TextWriter inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// UTF-8 names the encoder's own promise rather than the stream's: every byte this writer
    /// produces is ASCII, which is a subset, so a consumer decoding as UTF-8 is always right.
    /// </remarks>
    public override Encoding Encoding => Encoding.UTF8;

    /// <summary>
    /// The <c>start</c> event: which command is running, and which build is running it.
    /// </summary>
    /// <param name="command">The FS-10 §1 verb.</param>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    internal void Start(string command)
    {
        ArgumentNullException.ThrowIfNull(command);

        Emit(new JsonObject
        {
            [EventKey] = StartEvent,
            ["engine"] = EngineInfo.Name,
            ["version"] = RendlioBuild.Version,
            ["command"] = command,
        });
    }

    /// <summary>
    /// Everything the FS-10 §6 summary block would have said, as events: the run's findings in the
    /// report's own FS-09 §6 order, then the terminal <c>result</c>.
    /// </summary>
    /// <param name="report">The sealed report — the only source, per FS-09 §7.</param>
    /// <param name="outputPath">What the run wrote, or <see langword="null"/> for a diagnose.</param>
    /// <param name="reportPath">Where the report was written, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    /// <remarks>
    /// <c>rendered</c> and <c>skipped</c> entries are omitted for the reason
    /// <see cref="HumanSummary"/> omits them: FS-09 §3 makes <c>skipped</c> "not a fidelity gap",
    /// and a <c>rendered</c> entry exists only in diagnose mode and is not a deviation either. A
    /// consumer that wants the full set reads the report, which is the artefact that carries it.
    /// </remarks>
    internal void Result(CompatibilityReport report, string? outputPath, string? reportPath)
    {
        ArgumentNullException.ThrowIfNull(report);

        foreach (FeatureEntry entry in report.Features.Where(static entry =>
            entry.Status is FeatureStatus.Approximated or FeatureStatus.Unsupported))
        {
            var feature = new JsonObject
            {
                [EventKey] = FeatureEvent,
                ["id"] = entry.Id,
                ["status"] = entry.Status.ToToken(),
                ["count"] = entry.Count,
                ["locationsTruncated"] = entry.LocationsTruncated,
            };

            if (entry.Detail is { Length: > 0 } detail)
            {
                feature["detail"] = detail;
            }

            feature["locations"] = new JsonArray(
                [.. entry.Locations.Select(location => JsonValue.Create(TextWarnings.DescribeLocation(location)))]);

            Emit(feature);
        }

        foreach (ReportWarning warning in report.Warnings)
        {
            var record = new JsonObject
            {
                [EventKey] = WarningEvent,
                ["code"] = warning.Code,
                ["severity"] = warning.Severity.ToToken(),
                ["message"] = warning.Message,
            };

            if (warning.Location is { } location)
            {
                record["location"] = TextWarnings.DescribeLocation(location);
            }

            Emit(record);
        }

        var result = new JsonObject
        {
            [EventKey] = ResultEvent,
            ["mode"] = report.Mode.ToToken(),
            ["status"] = report.Result.Status.ToToken(),
            ["exitCode"] = report.Result.ExitCode,
            ["pages"] = report.PageCount,
            ["totalMs"] = report.Timings.TotalMs,
        };

        // Both destinations are absent rather than null when there is none: FS-10 §6 drops the
        // clause it cannot fill, and a consumer testing for the key gets the same answer.
        if (outputPath is not null)
        {
            result["output"] = outputPath;
        }

        if (reportPath is not null)
        {
            result["report"] = reportPath;
        }

        Emit(result);
    }

    /// <inheritdoc/>
    public override void Write(char value)
    {
        if (value == '\n')
        {
            FlushLine();
            return;
        }

        // Dropped rather than carried: a CRLF host newline would otherwise put a stray carriage
        // return inside the JSON string of every message event.
        if (value != '\r')
        {
            _pending.Append(value);
        }
    }

    /// <inheritdoc/>
    public override void Write(string? value)
    {
        if (value is null)
        {
            return;
        }

        foreach (char character in value)
        {
            Write(character);
        }
    }

    /// <inheritdoc/>
    public override void WriteLine() => FlushLine();

    /// <inheritdoc/>
    public override void WriteLine(string? value)
    {
        Write(value);
        FlushLine();
    }

    /// <inheritdoc/>
    public override void Flush() => _inner.Flush();

    /// <summary>Writes one event, compact, on its own line.</summary>
    /// <param name="record">The event object.</param>
    /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
    internal void Emit(JsonObject record)
    {
        ArgumentNullException.ThrowIfNull(record);

        // Any prose written without a trailing newline goes first, so an event can never be
        // appended to a half-finished message line and break the one-object-per-line promise.
        if (_pending.Length > 0)
        {
            FlushLine();
        }

        _inner.Write(JsonSerializer.Serialize(record, JsonOptions));
        _inner.Write('\n');
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && _pending.Length > 0)
        {
            FlushLine();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Turns the buffered prose into a <c>message</c> event, or drops it when it is blank.
    /// </summary>
    /// <remarks>
    /// A blank line is dropped rather than emitted as an empty message: this binary separates
    /// blocks of prose with them, and <c>{"event":"message","text":""}</c> would put that
    /// typography into a stream nothing reads for layout.
    /// </remarks>
    private void FlushLine()
    {
        string text = _pending.ToString();
        _pending.Clear();

        if (text.Length == 0)
        {
            return;
        }

        _inner.Write(JsonSerializer.Serialize(
            new JsonObject
            {
                [EventKey] = MessageEvent,
                ["text"] = text,
            },
            JsonOptions));
        _inner.Write('\n');
    }
}
