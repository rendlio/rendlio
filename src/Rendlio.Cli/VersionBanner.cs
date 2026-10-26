using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The FS-10 §3 version banner — <c>Rendlio Sheets &lt;semver&gt; (&lt;release-date&gt;,
/// &lt;commit&gt;)</c> — rendered once for both places §3 prints it: <c>rendlio --version</c> and
/// <c>rendlio sheets version</c>.
/// </summary>
/// <remarks>
/// <para>
/// One renderer because §3 says the two print "the same banner line", and two renderers is how that
/// stops being true. <c>rendlio sheets version</c> also owes <c>irVersion</c>,
/// <c>reportSchemaVersion</c> and a <c>--json</c> variant, which arrive with that command's own work
/// and extend this line rather than replace it.
/// </para>
/// <para>
/// Every component is a build stamp read from the assembly — never the clock, the environment or a
/// git probe (FS-00 §9). On a development build the date is <c>1970-01-01</c> by design (FS-15 §7
/// item 4) and the commit is <see cref="RendlioBuild.UnknownCommit"/> when the build carried no
/// source-control information (FS-10 OPEN-4).
/// </para>
/// </remarks>
public static class VersionBanner
{
    /// <summary>The banner, without a trailing newline.</summary>
    /// <exception cref="InvalidOperationException">
    /// This build carries no FS-15 §7 release-date stamp — see <see cref="RendlioBuild.ReleaseDate"/>.
    /// </exception>
    public static string Line =>
        $"{EngineInfo.Name} {RendlioBuild.Version} ({RendlioBuild.ReleaseDate}, {RendlioBuild.Commit})";
}
