using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The FS-10 §3 version banner — <c>Rendlio Sheets &lt;semver&gt; (&lt;release-date&gt;,
/// &lt;commit&gt;)</c> — rendered once for both places §3 prints it: <c>rendlio --version</c> and
/// <c>rendlio sheets version</c>; and the rest of what §3 gives the command, in both the plain and
/// the <c>--json</c> shape.
/// </summary>
/// <remarks>
/// <para>
/// One renderer because §3 says the two print "the same banner line", and two renderers is how that
/// stops being true. <c>rendlio sheets version</c> owes <c>irVersion</c> and
/// <c>reportSchemaVersion</c> as well, which extend the banner rather than replace it — so
/// <see cref="Lines"/> begins with <see cref="Line"/> and <see cref="Json"/> carries the banner's
/// three components as fields of the same object.
/// </para>
/// <para>
/// Every component is a build stamp read from the assembly — never the clock, the environment or a
/// git probe (FS-00 §9). On a development build the date is <c>1970-01-01</c> by design (the
/// development fallback of the release-date stamp in <c>Directory.Build.props</c>) and the commit is <see cref="RendlioBuild.UnknownCommit"/> when the build carried no
/// source-control information (FS-10 OPEN-4).
/// </para>
/// <para>
/// <b>Both shapes go to stderr</b>, like everything else this binary prints. FS-10 §1 gives stdout
/// to document bytes under <c>-o -</c> and states no exception, and §3 adds none — including for
/// <c>--json</c>, where a machine consumer would ordinarily expect stdout. That reading, and the
/// case against it, is <b>FS-10 OPEN-6</b>; stderr is the documented fallback and the stub CLI's
/// behaviour.
/// </para>
/// </remarks>
public static class VersionBanner
{
    /// <summary>
    /// The <c>irVersion</c> label and JSON key (FS-10 §3, FS-08 §2): the newest version this build writes.
    /// </summary>
    public const string IrVersionKey = "irVersion";

    /// <summary>The <c>reportSchemaVersion</c> label and JSON key (FS-10 §3, FS-09 §2).</summary>
    public const string ReportSchemaVersionKey = "reportSchemaVersion";

    /// <summary>The product-name key of the <c>--json</c> object.</summary>
    public const string NameKey = "name";

    /// <summary>The semver key of the <c>--json</c> object.</summary>
    public const string VersionKey = "version";

    /// <summary>The release-date key of the <c>--json</c> object.</summary>
    public const string ReleaseDateKey = "releaseDate";

    /// <summary>The commit key of the <c>--json</c> object.</summary>
    public const string CommitKey = "commit";

    // The report form's encoder, named rather than inherited: every string this binary prints is
    // ASCII (docs/DEVELOPMENT.md §6 row 5), and JavaScriptEncoder.Default escapes every
    // non-ASCII character as \uXXXX, so a build stamp carrying one cannot put a raw byte above
    // 0x7F on stderr. Same encoder CanonicalOptions names, for the same kind of reason.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.Default,
    };

    /// <summary>The banner, without a trailing newline.</summary>
    /// <exception cref="InvalidOperationException">
    /// This build carries no release-date stamp — see <see cref="RendlioBuild.ReleaseDate"/>.
    /// </exception>
    public static string Line =>
        $"{EngineInfo.Name} {RendlioBuild.Version} ({RendlioBuild.ReleaseDate}, {RendlioBuild.Commit})";

    /// <summary>
    /// Everything FS-10 §3 gives <c>rendlio sheets version</c>, one line each: the banner, then
    /// <c>irVersion</c> and <c>reportSchemaVersion</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">See <see cref="Line"/>.</exception>
    public static IReadOnlyList<string> Lines =>
    [
        Line,
        $"{IrVersionKey}: {IrJson.IrVersionWithTiles}",
        $"{ReportSchemaVersionKey}: {CompatibilityReport.SchemaVersion}",
    ];

    /// <summary>
    /// The same facts as one JSON object — FS-10 §3's <c>--json</c> variant.
    /// </summary>
    /// <returns>The object, on one line, with no trailing newline.</returns>
    /// <exception cref="InvalidOperationException">See <see cref="Line"/>.</exception>
    /// <remarks>
    /// §3 names the four banner components and the two version fields and does not spell the
    /// object. The key set is therefore derived rather than invented: <c>name</c>,
    /// <c>version</c> and <c>releaseDate</c> are FS-09 §2's <c>engine</c> block's own spellings for
    /// exactly these three values, <c>irVersion</c> and <c>reportSchemaVersion</c> are §3's own
    /// words, and <c>commit</c> is the one component neither document had already named. Keys are
    /// ordinal-ascending and the object is flat, which is FS-10 §7.1's rule for this repo's
    /// canonical JSON — flat rather than nesting an <c>engine</c> block, because that block belongs
    /// to the FS-09 report envelope and this is not one.
    /// </remarks>
    public static string Json() => JsonSerializer.Serialize(
        new JsonObject
        {
            [CommitKey] = RendlioBuild.Commit,
            [IrVersionKey] = IrJson.IrVersionWithTiles,
            [NameKey] = EngineInfo.Name,
            [ReleaseDateKey] = RendlioBuild.ReleaseDate,
            [ReportSchemaVersionKey] = CompatibilityReport.SchemaVersion,
            [VersionKey] = RendlioBuild.Version,
        },
        JsonOptions);
}
