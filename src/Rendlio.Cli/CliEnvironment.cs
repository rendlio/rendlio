using Rendlio.Licensing;
using Rendlio.Ooxml;

namespace Rendlio.Cli;

/// <summary>
/// The FS-10 §7 environment surface: every variable name this binary recognises, and the one
/// discipline all of them are read with.
/// </summary>
/// <remarks>
/// <para>
/// <b>§7's list is a closed set, and this type is it.</b> The section names nine things —
/// <c>RENDLIO_FONTS_DIR</c>, <c>RENDLIO_CULTURE</c>,
/// <c>RENDLIO_RECALCULATE</c>, <c>RENDLIO_TIMEOUT</c>, <c>RENDLIO_MAX_MEMORY</c>, "all
/// <c>RENDLIO_MAX_*</c> limit overrides (FS-12 table)", <c>RENDLIO_SANDBOX=1</c> and
/// <c>NO_COLOR</c> — and nothing else. FS-00 §2 then says an unrecognised <c>RENDLIO_*</c> name is
/// "ignored, never an error". That disposition is <em>structural</em> here rather than a branch:
/// this binary only ever asks <see cref="CliHost.Environment"/> for a name on this list, so a
/// variable it has never heard of is not something it declines to act on — it is something it
/// never looks at. There is no place a future <c>RENDLIO_FUTURE_KNOB</c> could be refused from,
/// which is the property FS-00 §2 needs shipped inside binaries that cannot be amended afterwards.
/// </para>
/// <para>
/// <b>The engine-prefixed form is deliberately absent.</b> FS-00 §2 sanctions
/// <c>RENDLIO_&lt;ENGINE&gt;_*</c> as the way one engine diverges from a family name, and FS-10 §7's
/// list carries no such row — so this binary looks up no engine-prefixed name at all, and adding
/// one would be inventing a contract users' CI files would then be written against.
/// </para>
/// <para>
/// <b>Unset and empty are one state (FS-12 §5).</b> §5 states it for its own overrides and gives
/// the reason in full: "clearing a variable is how a host removes one, and on Windows the two
/// states are indistinguishable". The reason is a platform fact rather than a property of a limit,
/// so <see cref="Value"/> applies it to every row above — see FS-10 OPEN-14, which records that
/// §7 does not restate the rule for its non-limit variables and that this is the documented
/// fallback.
/// </para>
/// <para>
/// <b>Which rows are read where.</b> Four are already resolved by the modules that own them and are
/// listed here only so the set is complete and assertable: the FS-12 §5 registry rows through
/// <see cref="ResourceLimits.FromEnvironment(Func{string, string?})"/>, and
/// <c>RENDLIO_SANDBOX</c> through <see cref="SandboxPolicy"/>, which FS-12 §16 reads <b>once</b> at
/// process start. This type does not read either — a second read of the sandbox flag is exactly
/// what §16's "once" forbids, and a second reader for a limit would be a second answer to what the
/// run's ceiling is.
/// </para>
/// </remarks>
internal static class CliEnvironment
{
    /// <summary>FS-10 §7 / FS-02: the default for <c>--culture</c>.</summary>
    internal const string CultureVariable = "RENDLIO_CULTURE";

    /// <summary>FS-10 §7 / FS-06 §1 step 1: the default for <c>--fonts-dir</c>, a path-list.</summary>
    internal const string FontsDirVariable = "RENDLIO_FONTS_DIR";

    /// <summary>FS-10 §7 / FS-11 §3.8: the default for <c>--recalculate</c>.</summary>
    internal const string RecalculateVariable = "RENDLIO_RECALCULATE";

    /// <summary>
    /// FS-10 §5 / FS-15 §4 item 2: a licence path or an inline JWS.
    /// </summary>
    /// <remarks>
    /// Recognised here and consumed nowhere in this build. FS-15 §4's discovery order is
    /// <see cref="LicenseProbe"/>'s and the licensing front wires it; the name is on this list so
    /// that the FS-10 §7 set is complete — a variable missing from it would be one this binary
    /// could never be shown to recognise — and it is spelled by reference to
    /// <see cref="LicenseProbe.EnvironmentVariable"/> rather than typed again, so the recognised
    /// name and the probed name cannot come apart.
    /// </remarks>
    internal const string LicenseVariable = LicenseProbe.EnvironmentVariable;

    /// <summary>
    /// FS-10 §7's one non-<c>RENDLIO_</c> row: suppress colour on the diagnostic stream.
    /// </summary>
    /// <remarks>
    /// FS-10 §7.1 exclusion class 3 keeps it out of the canonical options form by name, beside the
    /// three presentation flags, so nothing about a run's identity turns on it. Outside the
    /// <c>RENDLIO_</c> prefix, so FS-00 §2's family rule does not reach it either — it is the
    /// cross-vendor convention, and this binary honours it rather than inventing a spelling.
    /// </remarks>
    internal const string NoColorVariable = "NO_COLOR";

    /// <summary>
    /// Every environment-variable name FS-10 §7 gives this binary, in §7's own order.
    /// </summary>
    /// <remarks>
    /// The FS-12 §5 rows are taken from <see cref="ResourceLimitRegistry.All"/> rather than typed
    /// out: §7 delegates them to "the FS-12 table" and §5 calls itself the single source of truth,
    /// so a limit added there is a name recognised here in the same edit. <c>RENDLIO_TIMEOUT</c>
    /// and <c>RENDLIO_MAX_MEMORY</c> are rows of that registry too, which is why they are not also
    /// spelled above.
    /// </remarks>
    internal static IReadOnlyList<string> Names { get; } =
    [
        LicenseVariable,
        FontsDirVariable,
        CultureVariable,
        RecalculateVariable,
        .. ResourceLimitRegistry.All.Select(static row => row.EnvironmentVariable),
        ResourceLimitRegistry.SandboxVariable,
        NoColorVariable,
    ];

    /// <summary>
    /// The separator between the entries of <see cref="FontsDirVariable"/>.
    /// </summary>
    /// <remarks>
    /// <b>FS-10 OPEN-13's documented fallback.</b> §7 calls the variable a "path-list" and neither
    /// it nor FS-06 §1 step 1 says what separates the paths. The host's own <c>PATH</c> separator
    /// is the fallback this build ships — <c>;</c> on Windows, <c>:</c> elsewhere — because it is
    /// the separator every other path-list a shell hands a process already uses, and because the
    /// alternatives are worse in a way that is specific rather than aesthetic: <c>:</c> everywhere
    /// cannot express <c>C:\fonts</c>, and <c>;</c> everywhere is not what a POSIX host's tooling
    /// composes. OPEN-13 carries the question and this is what it points at.
    /// </remarks>
    internal static char PathListSeparator => Path.PathSeparator;

    /// <summary>
    /// Reads one recognised variable, treating the empty string as unset.
    /// </summary>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <returns>The value, or <see langword="null"/> when the variable is unset or empty.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="name"/> is not one of <see cref="Names"/>. A guard rather than a
    /// convenience: the FS-00 §2 ignore-unknown property is that this binary reads only the names
    /// FS-10 §7 gives it, and a lookup of anything else is a defect in this project rather than
    /// something a host did.
    /// </exception>
    internal static string? Value(CliHost host, string name)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(name);

        if (!Names.Contains(name, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(name), name, null);
        }

        string? raw = host.Environment(name);
        return string.IsNullOrEmpty(raw) ? null : raw;
    }

    /// <summary>
    /// Splits a path-list into its entries, in the order the host wrote them.
    /// </summary>
    /// <param name="value">The variable's value, or <see langword="null"/> when it is not set.</param>
    /// <returns>The paths; empty when the variable is not set or names none.</returns>
    /// <remarks>
    /// Empty entries are dropped rather than carried: <c>a;;b</c> and a trailing separator are how
    /// a path-list gets composed by concatenation, and an empty string names no directory at all —
    /// the one value <c>--fonts-dir</c> itself refuses, for the reason
    /// <see cref="ConvertOptionsReader"/> gives, because FS-10 §7.1 would echo it as a directory
    /// this run scanned. Nothing else is done to an entry: no expansion, no normalisation, no
    /// rooting, which is the flag row's rule and applies here for the same reasons.
    /// </remarks>
    internal static IReadOnlyList<string> PathList(string? value) =>
        value is null
            ? []
            : value.Split(PathListSeparator, StringSplitOptions.RemoveEmptyEntries);
}
