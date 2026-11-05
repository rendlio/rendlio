using Rendlio.Licensing;
using Rendlio.Ooxml;

namespace Rendlio.Cli;

/// <summary>
/// Everything this binary reads from outside its own arguments: the FS-12 §16 sandbox policy,
/// today's date, the environment, and FS-15 §4's licence-discovery inputs.
/// </summary>
/// <remarks>
/// <para>
/// FS-00 §3 R4 keeps ambient state out of the engine, so every read of it is the host's. Naming the
/// three as one value rather than passing them one by one does two things: it is what a later
/// command (<c>convert</c>) will need whole, and it puts the environment behind a
/// function a test can supply — a test that set <c>RENDLIO_TIMEOUT</c> in the process would be
/// setting it for every other test in the assembly, and for whichever of them the runner happened to
/// start next.
/// </para>
/// <para>
/// <see cref="Sandbox"/> is carried rather than derived from <see cref="Environment"/> because
/// FS-12 §16 reads the flag <b>once at process start</b> and <see cref="SandboxPolicy.Current"/> is
/// that read: deriving it per run would make a host that changed the variable mid-process get a
/// half-sandboxed one.
/// </para>
/// </remarks>
/// <param name="Sandbox">The FS-12 §16 policy in force.</param>
/// <param name="Today">
/// Today's date in UTC — FS-10 §2's default for <c>--reference-date</c>, which FS-10 §7.1 requires
/// the options echo to carry as a value rather than as a null.
/// </param>
/// <param name="Environment">
/// Reads one environment variable, <see langword="null"/> when it is not set. FS-12 §5's
/// <c>RENDLIO_MAX_*</c> registry is resolved through it.
/// </param>
public sealed record CliHost(
    SandboxPolicy Sandbox,
    DateOnly Today,
    Func<string, string?> Environment)
{
    /// <summary>
    /// FS-15 §4's discovery inputs for this run, with no <c>--license</c> path yet: the
    /// <c>RENDLIO_LICENSE</c> value, the working directory and the user profile directory.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An <c>init</c> property whose default probes <b>nothing</b>, deliberately. All three inputs
    /// are one per process, so a default that read them would make every test that did not think
    /// about licensing depend on whether the operator running the suite happens to have a
    /// <c>~/.rendlio/Rendlio.Sheets.license</c> or an exported <c>RENDLIO_LICENSE</c> — which
    /// changes exit codes (FS-15 §12). Nothing found is FS-15 §4 item 5, which is a stated outcome
    /// rather than a special case, so the safe default is also a real one.
    /// </para>
    /// <para>
    /// The explicit path is filled in per invocation with <c>with</c> rather than carried here: §4
    /// item 1 is argv's, and this record is what a run reads from <em>outside</em> its arguments.
    /// </para>
    /// </remarks>
    public LicenseProbe License { get; init; } = new(
        ExplicitPath: null,
        EnvironmentValue: null,
        WorkingDirectory: null,
        HomeDirectory: null);

    /// <summary>
    /// The values this process actually has.
    /// </summary>
    /// <returns>The host context for a real run.</returns>
    /// <remarks>
    /// The one place in this binary that reads the clock. <see cref="DateTime.UtcNow"/> and not
    /// <c>DateTime.Now</c>: the latter is one of the three APIs RENDLIO002 bans outright, and a
    /// reference date that moved with the operator's time zone would make two runs of one workbook
    /// on one day disagree about which day it was.
    /// <para>
    /// <see cref="License"/> comes from <see cref="LicenseProbe.FromProcess"/> rather than from
    /// <see cref="Environment"/> and a pair of directory reads: FS-15 §4 is the licensing module's
    /// own row and that method is documented as the one place in <c>src/Rendlio.Licensing</c> that
    /// touches the environment, so re-deriving the three here would be a second reading of §4.
    /// </para>
    /// </remarks>
    public static CliHost Process() => new(
        SandboxPolicy.Current,
        DateOnly.FromDateTime(DateTime.UtcNow),
        static name => System.Environment.GetEnvironmentVariable(name))
    {
        License = LicenseProbe.FromProcess(),
    };

    /// <summary>
    /// The FS-12 §5 limits registry for this run, after the environment.
    /// </summary>
    /// <returns>The limits, before any CLI flag is applied.</returns>
    /// <exception cref="LimitOverrideException">
    /// An override is set to a value FS-12 §5 cannot read. §5 classes it as a usage error, exit 3 —
    /// see the caller, which refuses with the exception's own message.
    /// </exception>
    public ResourceLimits Limits() => ResourceLimits.FromEnvironment(Environment);
}
