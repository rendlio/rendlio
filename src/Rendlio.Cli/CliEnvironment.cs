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
/// so <see cref="Value"/> applies it to every row above — see FS-10 OPEN-16, which records that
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
    /// <b>FS-10 OPEN-15's documented fallback.</b> §7 calls the variable a "path-list" and neither
    /// it nor FS-06 §1 step 1 says what separates the paths. The host's own <c>PATH</c> separator
    /// is the fallback this build ships — <c>;</c> on Windows, <c>:</c> elsewhere — because it is
    /// the separator every other path-list a shell hands a process already uses, and because the
    /// alternatives are worse in a way that is specific rather than aesthetic: <c>:</c> everywhere
    /// cannot express <c>C:\fonts</c>, and <c>;</c> everywhere is not what a POSIX host's tooling
    /// composes. OPEN-15 carries the question and this is what it points at.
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
    /// One line on what a recognised variable does, for the FS-10 §8 spec's
    /// <c>environmentVariables</c> table.
    /// </summary>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <returns>The description, ASCII, one line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="name"/> is not one of <see cref="Names"/> — the same guard
    /// <see cref="Value"/> applies, for the same reason.
    /// </exception>
    /// <remarks>
    /// The FS-12 §5 rows are described from the registry row itself — the limit's name as §5's
    /// table prints it and the code its breach raises — rather than typed per variable, so a limit
    /// added to the registry is described here in the same edit. The two rows with a §2 flag say
    /// so, because their unit is the surprise: <c>RENDLIO_MAX_MEMORY</c> counts bytes where
    /// <c>--max-memory</c> counts megabytes (FS-12 §5).
    /// </remarks>
    internal static string Describe(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!Names.Contains(name, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(name), name, null);
        }

        if (string.Equals(name, LicenseVariable, StringComparison.Ordinal))
        {
            return $"a licence file path or an inline licence; the environment form of "
                + $"{LicenseProbe.CommandLineOption}, read second in FS-15's discovery order";
        }

        if (string.Equals(name, FontsDirVariable, StringComparison.Ordinal))
        {
            return $"a path-list of user font directories, separated by the host's PATH separator; "
                + $"the environment form of {CliGrammar.FontsDirOption}";
        }

        if (string.Equals(name, CultureVariable, StringComparison.Ordinal))
        {
            return $"the environment form of {CliGrammar.CultureOption}";
        }

        if (string.Equals(name, RecalculateVariable, StringComparison.Ordinal))
        {
            return $"the environment form of {CliGrammar.RecalculateOption}";
        }

        if (string.Equals(name, ResourceLimitRegistry.SandboxVariable, StringComparison.Ordinal))
        {
            return "=1 selects the FS-12 sandbox mode for untrusted-upload hosts: user and system "
                + "fonts refused, strict-v1 refused, a 60 s default timeout, and every refused option "
                + "reported as W8112 at exit 3";
        }

        if (string.Equals(name, NoColorVariable, StringComparison.Ordinal))
        {
            return "the cross-vendor convention for no colour on stderr; presentation only, so it "
                + "never enters the options echo";
        }

        LimitDefinition row = ResourceLimitRegistry.All.First(
            row => string.Equals(row.EnvironmentVariable, name, StringComparison.Ordinal));

        string limit = $"the FS-12 {LimitName(row.Kind)} limit; a breach raises {row.WarningCode}";
        return row.Kind switch
        {
            LimitKind.Timeout => $"{limit}. Whole seconds; the environment form of {ResourceLimits.TimeoutFlag}",
            LimitKind.Memory => $"{limit}. Bytes, where {ResourceLimits.MaxMemoryFlag} counts megabytes; "
                + "no cap unless one is set",
            _ => $"overrides {limit}",
        };
    }

    /// <summary>
    /// The limit's name as FS-12 §5's registry table prints it, in ASCII.
    /// </summary>
    /// <remarks>
    /// One phrase per <see cref="LimitKind"/> rather than a rendering of the enum member, because
    /// the table's first column is what an operator reading FS-12 looks a variable up by.
    /// <c>CliSpecModelContractTests</c> holds every phrase against that column.
    /// </remarks>
    private static string LimitName(LimitKind kind) => kind switch
    {
        LimitKind.FileSize => "input file size",
        LimitKind.ZipEntries => "ZIP entry count",
        LimitKind.UncompressedTotal => "total uncompressed bytes",
        LimitKind.EntryUncompressed => "per-entry uncompressed bytes",
        LimitKind.CompressionRatio => "per-entry compression ratio",
        LimitKind.XmlDepth => "XML element depth",
        LimitKind.SharedStrings => "shared-string entries",
        LimitKind.StringLength => "single string length",
        LimitKind.Styles => "style records (cellXfs entries)",
        LimitKind.MergedRanges => "merged ranges",
        LimitKind.ImagesPerSheet => "images per sheet",
        LimitKind.ImagePixels => "pixels per image decode",
        LimitKind.Sheets => "sheet count",
        LimitKind.UsedRangeCells => "used-range cells (workbook total)",
        LimitKind.Pages => "pages (workbook total)",
        LimitKind.GridEntries => "grid entries (workbook total)",
        LimitKind.Timeout => "wall-clock timeout",
        LimitKind.Memory => "memory soft cap",
        LimitKind.CfRulesPerSheet => "CF rules per sheet (FS-04)",
        LimitKind.CfStatsDomainCells => "cells in one CF rule's statistics domain (FS-04)",
        LimitKind.CfEvaluations => "CF (rule x cell) evaluations per sheet (FS-04)",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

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
