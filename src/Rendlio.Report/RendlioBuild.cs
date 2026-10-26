using System.Globalization;
using System.Reflection;

namespace Rendlio.Report;

/// <summary>
/// What this build says about itself: its version, its commit, and the FS-15 §7 release-date
/// stamp. Read once from the assembly's own attributes — never from the clock, the environment or
/// the filesystem — so the answer is a property of the binary and identical on every host that
/// runs it (FS-00 §3 R4).
/// </summary>
/// <remarks>
/// <para>
/// Engine-internal in the FS-09 §6 sense — a contract between this repo's projects, not part of
/// the FS-14 public facade — and public in C# for one reason: three projects read it and none of
/// them may acquire a project reference to do so. <see cref="Engine"/> is the FS-09 §2 report
/// envelope's <c>engine</c> block (<c>Rendlio.Engine</c>), <see cref="Version"/> and
/// <see cref="Commit"/> are the FS-10 §3 version banner (<c>Rendlio.Cli</c>), and
/// <see cref="ReleaseDate"/> is FS-15 §7 item 2's perpetual-licence rule
/// (<c>Rendlio.Licensing</c>). All three already see <c>Rendlio.Report</c>: FS-00 §4 makes it a
/// leaf with no project references of its own, which is exactly what a value every layer needs
/// requires.
/// </para>
/// <para>
/// Reflection, and deliberately: FS-15 §7 specifies an assembly attribute, and the values are
/// read once into <see langword="static"/> properties, so nothing here is on a hot path or in the
/// way of trimming (the attributes are on this assembly, which is always present).
/// </para>
/// </remarks>
public static class RendlioBuild
{
    /// <summary>
    /// The release date a build with no <c>SOURCE_DATE_EPOCH</c> carries — FS-15 §7 item 4.
    /// </summary>
    /// <remarks>
    /// The epoch. It is deliberately not today's date: that would make the build
    /// non-reproducible, and it is the one substitution <c>Directory.Build.props</c> warns against by name.
    /// </remarks>
    public const string DevelopmentReleaseDate = "1970-01-01";

    /// <summary>The format FS-15 §7 and FS-09 §2 write the release date in.</summary>
    public const string ReleaseDateFormat = "yyyy-MM-dd";

    /// <summary>
    /// What <see cref="Commit"/> reads when the build carries no source-control stamp.
    /// </summary>
    /// <remarks>
    /// FS-10 §3 prints a commit in the version banner but does not say what an unstamped build
    /// prints, so FS-10 OPEN-4 records the gap and this token is its documented fallback: the
    /// banner keeps one shape on every build, and says plainly that it does not know, rather
    /// than quietly losing a field. FS-15 §7 item 4 sets the same precedent for the date.
    /// </remarks>
    public const string UnknownCommit = "unknown";

    /// <summary>
    /// The key <c>Directory.Build.props</c> stamps the release date under on every assembly, as
    /// an <see cref="AssemblyMetadataAttribute"/>.
    /// </summary>
    /// <remarks>
    /// The repo-wide half of FS-15 §7 item 1's "every release assembly": the strongly-typed
    /// <see cref="RendlioReleaseDateAttribute"/> would need every project to reference this one,
    /// which FS-00 §4's leaf-library layout forbids, so the diagnostic stamp travels as metadata
    /// and the typed stamp lives here. Same property, same value, and asserted to agree.
    /// </remarks>
    public const string ReleaseDateMetadataKey = "RendlioReleaseDate";

    /// <summary>
    /// The release date of this build, <c>yyyy-MM-dd</c> — FS-15 §7's stamp.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The assembly carries no <see cref="RendlioReleaseDateAttribute"/>, or its value is not an
    /// ISO date. See the remarks: this is a build defect and it is raised rather than defaulted.
    /// </exception>
    /// <remarks>
    /// It throws rather than falling back to <see cref="DevelopmentReleaseDate"/>, which is the
    /// one dangerous default in this type: a release build that had lost its stamp and quietly
    /// assumed the development date would report the wrong release date in every report and
    /// banner, silently. The stamp is applied unconditionally by
    /// <c>Directory.Build.props</c>, so its absence means it was removed; loud is correct.
    /// </remarks>
    public static string ReleaseDate => Stamp.Value.ReleaseDate;

    /// <summary>
    /// This build's version, as semver — the <c>&lt;semver&gt;</c> of the FS-10 §3 banner and the
    /// <c>engine.version</c> of the FS-09 §2 report.
    /// </summary>
    /// <remarks>
    /// The informational version with any <c>+</c> build metadata removed, so a prerelease
    /// suffix survives (<c>1.2.0-rc.1</c>) and the commit does not.
    /// </remarks>
    public static string Version => Stamp.Value.Version;

    /// <summary>
    /// The commit this build came from, or <see cref="UnknownCommit"/> when it carries no
    /// source-control stamp (FS-10 OPEN-4).
    /// </summary>
    /// <remarks>
    /// The build metadata the SDK appends to the informational version from
    /// <c>SourceRevisionId</c>. Build-time data, so reading it is not the runtime probe FS-00 §9
    /// forbids — nothing here asks the environment or the filesystem what commit is checked out.
    /// </remarks>
    public static string Commit => Stamp.Value.Commit;

    /// <summary>
    /// This build's identity as the FS-09 §2 report envelope's <c>engine</c> block wants it.
    /// </summary>
    /// <remarks>
    /// One accessor rather than two call sites composing <see cref="EngineInfo"/> themselves, so
    /// a report and a version banner cannot disagree about which build produced them.
    /// </remarks>
    public static EngineInfo Engine => Stamp.Value.Engine;

    /// <summary>
    /// Reads the FS-15 §7 stamp off an assembly, validating it.
    /// </summary>
    /// <param name="assembly">The assembly to read.</param>
    /// <returns>The release date, <c>yyyy-MM-dd</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="assembly"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The stamp is absent or is not an ISO date in <see cref="ReleaseDateFormat"/>.
    /// </exception>
    /// <remarks>
    /// Internal because a caller has no business asking about an assembly other than this one —
    /// <see cref="ReleaseDate"/> is the surface — and because the absent and malformed branches
    /// are the two that matter and neither can be reached through it on a correctly built
    /// assembly. Same argument as the internal overload of <c>OutputProtocol.Run</c>.
    /// </remarks>
    internal static string ReadReleaseDate(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        string? stamped = assembly.GetCustomAttribute<RendlioReleaseDateAttribute>()?.Date;
        if (stamped is null)
        {
            throw new InvalidOperationException(
                $"'{assembly.GetName().Name}' carries no [assembly: RendlioReleaseDate(...)]. "
                + "FS-15 §7 validates every licence against that stamp, so a build without one "
                + "cannot answer whether a licence covers it. Directory.Build.props applies it "
                + $"unconditionally — from $(RendlioReleaseDate), '{DevelopmentReleaseDate}' when "
                + "SOURCE_DATE_EPOCH is unset — so this means the stamp was removed.");
        }

        // Exact, invariant, no styles: the stamp is machine-written and machine-read, and a
        // lenient parse would accept a value FS-09 §2's schema would then reject in the report.
        if (!DateOnly.TryParseExact(
                stamped,
                ReleaseDateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _))
        {
            throw new InvalidOperationException(
                $"'{assembly.GetName().Name}' is stamped with release date '{stamped}', which is "
                + $"not '{ReleaseDateFormat}'. FS-15 §7 compares it against a licence's "
                + "maintenance_until and FS-09 §2 writes it into every report, so an unparseable "
                + "stamp is a build defect rather than a value to work around.");
        }

        return stamped;
    }

    /// <summary>Everything this build says about itself, read once.</summary>
    /// <param name="Version">Semver, without build metadata.</param>
    /// <param name="Commit">Build metadata, or <see cref="UnknownCommit"/>.</param>
    /// <param name="ReleaseDate">The FS-15 §7 stamp.</param>
    private sealed record BuildStamp(string Version, string Commit, string ReleaseDate)
    {
        /// <summary>The FS-09 §2 <c>engine</c> block for this build.</summary>
        internal EngineInfo Engine { get; } = new(Version, ReleaseDate);
    }

    /// <summary>
    /// The one read of this assembly's attributes.
    /// </summary>
    /// <remarks>
    /// A nested type holding a single value rather than four static fields on
    /// <see cref="RendlioBuild"/>, for the reason <c>SandboxPolicy.ProcessPolicy</c> gives:
    /// static initialisers run in declaration order, so an <see cref="Engine"/> composed from two
    /// sibling initialisers would silently depend on where those two happen to be written. One
    /// field makes the order irrelevant instead of load-bearing, and keeps the read lazy —
    /// nothing is touched until something asks.
    /// </remarks>
    private static class Stamp
    {
        internal static readonly BuildStamp Value = Read();

        private static BuildStamp Read()
        {
            Assembly assembly = typeof(RendlioBuild).Assembly;

            // The SDK writes AssemblyInformationalVersion on every build and appends
            // "+<SourceRevisionId>" when source-control information is available. The
            // AssemblyVersion fallback exists for a host that strips attributes; it is
            // three-part, because a fourth component is not semver.
            string informational =
                assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3)
                ?? throw new InvalidOperationException(
                    $"'{assembly.GetName().Name}' carries neither an informational version nor an "
                    + "assembly version, so this build cannot state its own version (FS-10 §3, "
                    + "FS-09 §2).");

            // Only the FIRST '+' separates semver from build metadata; semver allows further
            // ones inside the metadata itself, and they belong to the commit half.
            int plus = informational.IndexOf('+', StringComparison.Ordinal);
            string version = plus < 0 ? informational : informational[..plus];
            string metadata = plus < 0 ? string.Empty : informational[(plus + 1)..];

            return new BuildStamp(
                version,
                metadata.Length == 0 ? UnknownCommit : metadata,
                ReadReleaseDate(assembly));
        }
    }
}
