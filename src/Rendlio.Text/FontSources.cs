using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// One font file a source offers to FS-06 §1's matcher: a name for the diagnostics, and a way to
/// read the bytes.
/// </summary>
/// <remarks>
/// <para>
/// The bytes are read on demand rather than handed over up front. The handle itself is cheap, so a
/// source can enumerate its whole set before anything is opened, which is what lets the resolver
/// apply FS-06 §1 step 1's ordinal-case-insensitive sort across the set rather than resolving in
/// whatever order the platform reported.
/// </para>
/// <para>
/// <b>A handle is read twice, not once.</b> FS-06 §1 matches on a face's own <c>name</c>, <c>OS/2</c>
/// and <c>head</c> tables, so the scan has to open every file a source offers to learn what it is;
/// it keeps none of their bytes (<see cref="FontCandidate"/>), and reads again the ones a
/// resolution actually chooses. Peak retention is one file at a time rather than the whole set,
/// which is what keeps a platform font set out of FS-12 §5's memory cap; the reads themselves
/// remain one per file per pass.
/// </para>
/// </remarks>
public sealed class FontFileHandle
{
    private readonly Func<byte[]> _read;

    /// <summary>Creates a handle.</summary>
    /// <param name="name">
    /// How the file is named to a user — a file name for a fonts directory. It is W5007's argument,
    /// and the key the resolver sorts on, so it must identify the file within its source and must
    /// not vary between two runs over the same set.
    /// </param>
    /// <param name="read">
    /// Reads the complete font file. Called once by the scan and once more if a resolution chooses
    /// this face, and may throw either time: FS-06 §1 step 1 turns a failure into W5007 and skips
    /// the file.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    public FontFileHandle(string name, Func<byte[]> read)
        : this(name, name, read)
    {
    }

    /// <summary>Creates a handle whose displayable location differs from its name.</summary>
    /// <param name="name">
    /// How the file is named to a user within its source — see the other constructor. This is the
    /// value FS-06 §1 step 1 sorts on and W5007 quotes, so it stays the file name and nothing
    /// wider.
    /// </param>
    /// <param name="location">
    /// Where the file is, as <c>rendlio sheets fonts list</c> prints it (FS-10 §3's <c>path</c>
    /// column): the full filesystem path for a fonts directory, the manifest resource name for a
    /// bundled face, the platform's own handle for a system face. Never compared and never sorted
    /// on — it is a display string, which is why it is carried beside <paramref name="name"/>
    /// rather than replacing it.
    /// </param>
    /// <param name="read">Reads the complete font file — see the other constructor.</param>
    /// <exception cref="ArgumentException">Either string is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    public FontFileHandle(string name, string location, Func<byte[]> read)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(location);
        ArgumentNullException.ThrowIfNull(read);
        Name = name;
        Location = location;
        _read = read;
    }

    /// <summary>The file's name within its source.</summary>
    public string Name { get; }

    /// <summary>Where the file is, for display only. <see cref="Name"/> when none was given.</summary>
    public string Location { get; }

    /// <summary>Reads the complete font file.</summary>
    /// <returns>The bytes.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    public byte[] Read() => _read();
}

/// <summary>
/// FS-06 §1 step 2's platform font set, behind a seam.
/// </summary>
/// <remarks>
/// <para>
/// A seam rather than a direct call, for the reason step 2 is off by default at all: the host's
/// font set is machine state, and FS-06 §1 makes determinism the product promise that keeps it out
/// of the output unless the user asks. A test that reached the real set would be asserting against
/// whatever fonts the machine running it happens to have — the same leak, one layer up.
/// </para>
/// <para>
/// Enumeration is expected to be a pure function of the machine's font set: same set, same
/// sequence. The resolver sorts what it gets anyway (FS-06 §1 step 1's rule, applied to both
/// scanned steps), so a source that reports in an unstable order still resolves deterministically.
/// </para>
/// </remarks>
public interface ISystemFontSource
{
    /// <summary>
    /// Every face the platform offers, as handles.
    /// </summary>
    /// <returns>The handles. Empty when the platform offers none.</returns>
    public IReadOnlyList<FontFileHandle> Enumerate();
}

/// <summary>
/// A system font source that offers nothing — the shape a host uses when it has no platform font
/// set to offer, and the value a sandboxed run may as well hold.
/// </summary>
/// <remarks>
/// Not the default of <see cref="FontResolverOptions.SystemFonts"/>: an empty source and a real one
/// behave identically until <c>--use-system-fonts</c> is passed, and defaulting to this would make
/// the flag silently do nothing on a correctly-configured host.
/// </remarks>
public sealed class EmptySystemFontSource : ISystemFontSource
{
    /// <summary>The shared instance.</summary>
    public static EmptySystemFontSource Instance { get; } = new();

    private EmptySystemFontSource()
    {
    }

    /// <inheritdoc/>
    public IReadOnlyList<FontFileHandle> Enumerate() => [];
}

/// <summary>
/// One row of FS-06 §3's metric-substitution table: the family to use instead, and why.
/// </summary>
/// <param name="UsedFamily">
/// The family to resolve instead, matched through FS-06 §1 step 3's bundled set by the same family
/// and style rules as any other request — so the table names a family and never a face.
/// </param>
/// <param name="Reason">
/// <see cref="FontSubstitutionReason.MetricSubstitute"/> for the seven rows whose substitute is a
/// metric clone of the requested family, and
/// <see cref="FontSubstitutionReason.MissingDefault"/> for the two Aptos rows, which have no
/// metric-compatible open substitute at all (FS-06 §3).
/// </param>
public sealed record MetricSubstitution(string UsedFamily, FontSubstitutionReason Reason)
{
    /// <summary>
    /// The row's <see cref="MetricSubstitutionRow.SubstituteAtBold"/> — FS-06 §3's "at the nearest
    /// weight" column, carried through to the resolver so the substitute is matched at the bold
    /// face whatever weight the request carried.
    /// </summary>
    public bool SubstituteAtBold { get; init; }
}

/// <summary>
/// FS-06 §1 step 4 — the §3 metric-substitution table, behind a seam.
/// </summary>
/// <remarks>
/// The table itself is <see cref="MetricSubstitutionTable"/>, which is what
/// <see cref="FontResolverOptions.MetricSubstitutions"/> defaults to. The seam remains because a
/// suite asserting step 4's mechanism — its reporting, its dedup, its place in the order — should
/// not have to assert it through the families the FS happens to publish, and because
/// <see cref="NoMetricSubstitutions"/> is the only way to ask what the pipeline does with step 4
/// removed.
/// </remarks>
public interface IMetricSubstitutionTable
{
    /// <summary>
    /// Maps a requested family onto a substitute family, or declines.
    /// </summary>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>The substitution, or <see langword="null"/> when the table has no row for it.</returns>
    public MetricSubstitution? Map(string requestedFamily);
}

/// <summary>An empty FS-06 §3 table: every family declines, so step 4 is a pass-through.</summary>
/// <remarks>
/// Not the default of <see cref="FontResolverOptions.MetricSubstitutions"/> — FS-06 §1 lists step 4
/// as a step of the pipeline, not as an option — so a conversion that holds this one resolves
/// Calibri through step 6 instead, which is honest (W5003, a <c>fonts.substitutions[]</c> row and a
/// <c>fonts.missing[]</c> entry) but names the last-resort face rather than the metric-compatible
/// one. It exists so that a suite can ask what the other five steps do on their own.
/// </remarks>
public sealed class NoMetricSubstitutions : IMetricSubstitutionTable
{
    /// <summary>The shared instance.</summary>
    public static NoMetricSubstitutions Instance { get; } = new();

    private NoMetricSubstitutions()
    {
    }

    /// <inheritdoc/>
    public MetricSubstitution? Map(string requestedFamily) => null;
}

/// <summary>
/// FS-06 §1 step 5b — the family-class name table, behind the same kind of seam step 4 has.
/// </summary>
/// <remarks>
/// The table itself is <see cref="FamilyClassTable"/>, which is what
/// <see cref="FontResolverOptions.FamilyClasses"/> defaults to. The seam remains for the reason
/// <see cref="IMetricSubstitutionTable"/>'s does: a suite asserting step 5b's mechanism should not
/// have to assert it through the families the FS happens to publish, and
/// <see cref="NoFamilyClassNames"/> is the only way to ask what the step does when the name table
/// says nothing — which is also what it does for every family the table has never heard of.
/// </remarks>
public interface IFamilyClassTable
{
    /// <summary>
    /// Sorts a requested family into one of FS-06 §1 step 5b's three classes, or declines.
    /// </summary>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>
    /// The class, or <see langword="null"/> when the table has no row for it — which step 5b reads
    /// as <see cref="FontFamilyClass.Sans"/>.
    /// </returns>
    public FontFamilyClass? Classify(string requestedFamily);
}

/// <summary>An empty FS-06 §1 step 5b name table: every family declines, so every one is sans.</summary>
/// <remarks>
/// Not the default of <see cref="FontResolverOptions.FamilyClasses"/> — §1 lists step 5b as a step
/// of the pipeline, not as an option — so a conversion that holds this one resolves Garamond to
/// Carlito instead of Liberation Serif. Still honest (W5003, a <c>fonts.substitutions[]</c> row and
/// a <c>fonts.missing[]</c> entry), and still the wrong kind of face, which is what the name table
/// exists to improve. It is also the only way to show that the improvement comes from the table
/// rather than from somewhere else in the step.
/// </remarks>
public sealed class NoFamilyClassNames : IFamilyClassTable
{
    /// <summary>The shared instance.</summary>
    public static NoFamilyClassNames Instance { get; } = new();

    private NoFamilyClassNames()
    {
    }

    /// <inheritdoc/>
    public FontFamilyClass? Classify(string requestedFamily) => null;
}

/// <summary>
/// What a <see cref="FontResolver"/> may reach, for one conversion (FS-06 §1).
/// </summary>
/// <remarks>
/// <para>
/// The flags that fill this in — <c>--fonts-dir</c>, <c>RENDLIO_FONTS_DIR</c> and
/// <c>--use-system-fonts</c>, and which of the first two wins — are FS-10 §2's surface. This record
/// is the resolved result of that, so FS-06 owns no flag parsing and FS-10 owns no resolution
/// order.
/// </para>
/// <para>
/// <see cref="Sandbox"/> is read rather than inferred from the other members, because
/// <c>RENDLIO_FONTS_DIR</c> arrives from the environment and an option-level check alone would
/// leave a route to a non-bundled font open under the sandbox (FS-06 §1, FS-12 §16.1–2, §12.4).
/// Refusing the flags up front with W8112 and exit 3 is FS-10's and FS-12's side of the same rule;
/// this side simply does not reach the sources.
/// </para>
/// </remarks>
public sealed record FontResolverOptions
{
    /// <summary>
    /// The fonts directories to scan for step 1, in the order they should be scanned.
    /// </summary>
    /// <remarks>
    /// A list because the flag is repeatable (FS-10 §2, §3) and because <c>--fonts-dir</c> beating
    /// <c>RENDLIO_FONTS_DIR</c> is a resolution the caller has already made. Each directory is
    /// scanned once, non-recursively; a directory that does not exist contributes nothing, which is
    /// FS-10's error to report if it wants one, not a font-resolution outcome.
    /// </remarks>
    public IReadOnlyList<string> FontDirectories { get; init; } = [];

    /// <summary>Whether <c>--use-system-fonts</c> was passed. Default off (FS-06 §1 step 2).</summary>
    public bool UseSystemFonts { get; init; }

    /// <summary>
    /// The platform font set step 2 reads when <see cref="UseSystemFonts"/> is set. Defaults to
    /// <see cref="SkiaSystemFontSource.Instance"/>; nothing touches it while the flag is off.
    /// </summary>
    public ISystemFontSource SystemFonts { get; init; } = SkiaSystemFontSource.Instance;

    /// <summary>
    /// FS-06 §3's table for step 4. Defaults to <see cref="MetricSubstitutionTable.Instance"/> —
    /// the eleven published rows — because §1 lists step 4 as a step of the pipeline rather than as an
    /// option a host may decline, and a host that forgot to wire it would silently resolve Calibri
    /// through the last resort.
    /// </summary>
    public IMetricSubstitutionTable MetricSubstitutions { get; init; } = MetricSubstitutionTable.Instance;

    /// <summary>
    /// FS-06 §1 step 5b's name table. Defaults to <see cref="FamilyClassTable.Instance"/> — the
    /// published rows — for the same reason <see cref="MetricSubstitutions"/> defaults to its
    /// table: §1 lists step 5b as a step of the pipeline rather than as an option a host may
    /// decline, and a host that forgot to wire it would resolve every unmapped family to the sans
    /// face whatever kind it was.
    /// </summary>
    public IFamilyClassTable FamilyClasses { get; init; } = FamilyClassTable.Instance;

    /// <summary>
    /// The run's sandbox policy. Defaults to <see cref="SandboxPolicy.Off"/> rather than
    /// <see cref="SandboxPolicy.Current"/>, so nothing here reads the process environment on a path
    /// the caller did not choose.
    /// </summary>
    public SandboxPolicy Sandbox { get; init; } = SandboxPolicy.Off;
}
