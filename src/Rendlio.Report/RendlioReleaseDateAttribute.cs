namespace Rendlio.Report;

/// <summary>
/// The date this build was released, stamped into the assembly at compile time — FS-15 §7 item 1.
/// </summary>
/// <remarks>
/// <para>
/// The value is <c>$(RendlioReleaseDate)</c> from the repo-root <c>Directory.Build.props</c>:
/// derived from <c>SOURCE_DATE_EPOCH</c> on a release build (the same variable that makes the
/// build reproducible) and <see cref="RendlioBuild.DevelopmentReleaseDate"/> otherwise.
/// </para>
/// <para>
/// It is read back by the FS-09 §2 report envelope (<c>engine.releaseDate</c>) and the FS-10 §3
/// version banner, and by nothing else — no clock, no network, no hidden state — so the stamp is
/// the one input a build cannot be wrong about.
/// </para>
/// <para>
/// Applied to <c>Rendlio.Report</c> in that project's own file, because this is where
/// <see cref="RendlioBuild"/> reads it from and FS-00 §4 makes this a leaf library every other
/// engine project can already see. The repo-wide <c>AssemblyMetadata</c> item in
/// <c>Directory.Build.props</c> puts the same value on every assembly for diagnostics; the two
/// are asserted to agree (<c>ReleaseDateStampTests</c>), so there is one date per build however
/// it is read.
/// </para>
/// </remarks>
/// <param name="date">The release date as <c>yyyy-MM-dd</c> (<see cref="RendlioBuild.ReleaseDateFormat"/>).</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class RendlioReleaseDateAttribute(string date) : Attribute
{
    /// <summary>The release date as written by the build, <c>yyyy-MM-dd</c>.</summary>
    /// <remarks>
    /// Kept as the string the build wrote rather than a <see cref="DateOnly"/>: an attribute
    /// argument has to be a compile-time constant, and parsing belongs where the value is
    /// validated — <see cref="RendlioBuild.ReleaseDate"/>.
    /// </remarks>
    public string Date { get; } = date;
}
