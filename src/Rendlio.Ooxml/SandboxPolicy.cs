using System.Collections.Immutable;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Why sandbox mode refuses an option (FS-12 §16). The reason never reaches the compat report —
/// W8112 has one message for every row — it is the categorisation that makes the deny-list
/// readable and that says which §16 item a row exists to satisfy.
/// </summary>
public enum SandboxDenialReason
{
    /// <summary>§16.1, §12.4 — a font source outside the bundled set, chosen by the caller.</summary>
    UserFontDirectory,

    /// <summary>§16.2, §12.4 — platform font enumeration, whose result is machine state.</summary>
    SystemFonts,

    /// <summary>§16.3 — the external strict-v1 recalculation engine (FS-11 §3.8).</summary>
    RecalculationEngine,

    /// <summary>
    /// §16.4 — a network-adjacent capability. Denied categorically: a row exists for the option
    /// whether or not anyone has argued the case for it in a sandbox.
    /// </summary>
    NetworkAdjacent,
}

/// <summary>
/// One row of the FS-12 §16 deny-list: an option sandbox mode refuses, and why.
/// </summary>
/// <param name="Option">
/// The option as its owning FS module spells it — a CLI flag including its leading dashes
/// (<c>--fonts-dir</c>), or an environment variable name (<c>RENDLIO_FONTS_DIR</c>). Compared
/// ordinally, so a caller passes the canonical spelling it resolved rather than raw argv.
/// </param>
/// <param name="DeniedValue">
/// The one value that is refused, or <see langword="null"/> when the option is refused whatever
/// it is set to. <c>--recalculate</c> is the reason this field exists: FS-12 §16.3 denies
/// <c>strict-v1</c> and leaves <c>off</c> — the only M1 mode — untouched.
/// </param>
/// <param name="Reason">Which §16 item the row satisfies.</param>
public sealed record SandboxDenial(string Option, string? DeniedValue, SandboxDenialReason Reason)
{
    /// <summary>
    /// The refused thing, spelled as FS-12 §16 spells it, and the text W8112 names. A
    /// value-scoped row reads <c>--recalculate=strict-v1</c> rather than <c>--recalculate</c>,
    /// because the option is not disabled — one of its values is, and a report that said
    /// otherwise would be wrong about the run the host can still make.
    /// </summary>
    public string Denied => DeniedValue is null ? Option : Option + "=" + DeniedValue;
}

/// <summary>
/// Sandbox mode (FS-12 §16): the <c>RENDLIO_SANDBOX=1</c> flag, read once, and the deny-list of
/// options it refuses. The playground (FS-16, M2) wraps a sandboxed CLI, but the flag is
/// engine-level so any host embedding Rendlio in an untrusted-upload path gets the same
/// protection.
/// </summary>
/// <remarks>
/// <para>
/// The deny-list lives here, next to the flag, because FS-12 §16.4 asks for exactly that: one
/// table, in code, that every option has to be checked against — so a feature cannot reach a
/// sandboxed host by nobody having thought about it. <b>Adding an option anywhere in Rendlio is
/// therefore also a decision about this list</b>, and a network-adjacent one is denied
/// categorically rather than argued.
/// </para>
/// <para>
/// Two obligations of §16 are capabilities rather than options, and are read from
/// <see cref="AllowsUserFontDirectories"/> and <see cref="AllowsSystemFonts"/> by whichever
/// module assembles the font sources FS-06 §1 resolves over. They are stated as properties of
/// the policy, not left implied by the deny-list, because a host can reach a font directory
/// without passing an option — <c>RENDLIO_FONTS_DIR</c> is read from the environment (FS-06 §1
/// step 1) — and §12.4 admits no route to a non-bundled font under the sandbox.
/// </para>
/// </remarks>
public sealed class SandboxPolicy
{
    /// <summary>The value of <c>RENDLIO_SANDBOX</c> that turns sandbox mode on. Nothing else does.</summary>
    public const string EnabledValue = "1";

    /// <summary>
    /// The <c>--recalculate</c> / <c>RENDLIO_RECALCULATE</c> value FS-12 §16.3 refuses.
    /// </summary>
    /// <remarks>
    /// Spelled here rather than taken from <c>RecalcMode.StrictV1.ToToken()</c>: that token is
    /// the FS-09 report schema's, and a schema revision must not be able to change which option
    /// value a sandbox refuses. When FS-11 §3.8's option surface lands it will own the accepted
    /// values, and the deny-list row below should then read from that constant — one spelling for
    /// the option, one for the schema, neither derived from the other.
    /// </remarks>
    public const string StrictV1 = "strict-v1";

    /// <summary>
    /// The default of <c>--recalculate</c>, which calculates what a file has no results for. A sandboxed
    /// run calculates nothing, so it is refused there when it is asked for, and is <c>off</c> when it is not.
    /// </summary>
    public const string Auto = "auto";

    private static readonly ImmutableArray<SandboxDenial> Rows =
    [
        // §16.1 and §12.4 — the user fonts directory, in both spellings FS-06 §1 step 1 admits.
        // "Any fonts-dir flag": the flag is repeatable and `rendlio sheets fonts list` takes it too
        // (FS-10 §2, §3), and matching the option name covers all of those uses.
        new("--fonts-dir", null, SandboxDenialReason.UserFontDirectory),
        new("RENDLIO_FONTS_DIR", null, SandboxDenialReason.UserFontDirectory),

        // §16.2 and §12.4 — system font enumeration. Flag-only: FS-10 §7 gives it no
        // environment spelling. Whether an explicitly-passed flag is W8112 or a silent no-op is
        // FS-12 OPEN-8; refusing is the fail-closed reading and the one that matches §16 items 1
        // and 3, and FS-00 §10 forbids the alternative of quietly converting with fonts the
        // caller did not ask for.
        new("--use-system-fonts", null, SandboxDenialReason.SystemFonts),

        // §16.3 — the two values that calculate cells. `--recalculate=off` stays available, so these
        // rows are value-scoped where the others are not.
        new("--recalculate", StrictV1, SandboxDenialReason.RecalculationEngine),
        new("RENDLIO_RECALCULATE", StrictV1, SandboxDenialReason.RecalculationEngine),
        new("--recalculate", Auto, SandboxDenialReason.RecalculationEngine),
        new("RENDLIO_RECALCULATE", Auto, SandboxDenialReason.RecalculationEngine),

        // §16.4 has no row yet: the engine has no network-adjacent option, and RENDLIO001 bans
        // System.Net outright (§13). The first one that is proposed belongs here.
    ];

    private SandboxPolicy(bool isEnabled)
    {
        IsEnabled = isEnabled;
    }

    /// <summary>
    /// The policy for this process, from <c>RENDLIO_SANDBOX</c> in the process environment.
    /// </summary>
    /// <remarks>
    /// FS-12 §16 says the flag is read once at process start, and this is that read: a
    /// <see langword="static"/> property initialised on first use and never re-read. Engine code
    /// never writes an environment variable — there is no <c>SetEnvironmentVariable</c> anywhere
    /// in <c>src/</c> — so "first use" and "process start" cannot observe different values, and
    /// a host that changes the variable mid-run does not get a half-sandboxed conversion.
    /// </remarks>
    public static SandboxPolicy Current => ProcessPolicy.Value;

    /// <summary>
    /// The policy of an ordinary, non-sandboxed run: nothing denied, every font source allowed.
    /// </summary>
    public static SandboxPolicy Off { get; } = new(isEnabled: false);

    /// <summary>The policy of a sandboxed run, for a host that decides by some route of its own.</summary>
    public static SandboxPolicy On { get; } = new(isEnabled: true);

    /// <summary>
    /// The FS-12 §16 deny-list, in §16 item order. Not conditional on
    /// <see cref="IsEnabled"/>: the table is what sandbox mode <em>means</em>, and reading it
    /// outside a sandbox is how a host documents its own surface.
    /// </summary>
    /// <remarks>
    /// Backed by an <see cref="ImmutableArray{T}"/> for the reason
    /// <see cref="ResourceLimitRegistry.All"/> is: a plain array handed out as
    /// <see cref="IReadOnlyList{T}"/> can be cast back and rewritten, and this one is a
    /// process-wide security table.
    /// </remarks>
    public static IReadOnlyList<SandboxDenial> DenyList => Rows;

    /// <summary>Whether <c>RENDLIO_SANDBOX=1</c> is in force for this run.</summary>
    public bool IsEnabled { get; }

    /// <summary>
    /// Whether the user fonts directory may be scanned — FS-06 §1 step 1. False under the
    /// sandbox (FS-12 §16.1, §12.4), whether the directory arrived by flag or by environment.
    /// </summary>
    public bool AllowsUserFontDirectories => !IsEnabled;

    /// <summary>
    /// Whether platform font enumeration may run — FS-06 §1 step 2. False under the sandbox
    /// (FS-12 §16.2, §12.4): bundled fonts only.
    /// </summary>
    public bool AllowsSystemFonts => !IsEnabled;

    /// <summary>
    /// Resolves the policy from an environment lookup.
    /// </summary>
    /// <param name="lookup">
    /// Reads one environment variable, returning <see langword="null"/> when it is not set.
    /// Injected rather than read from the process for the reason
    /// <see cref="ResourceLimits.FromEnvironment(Func{string, string?})"/> gives: the resolution
    /// stays a pure function of its input (FS-00 §3 R4).
    /// </param>
    /// <returns><see cref="On"/> when the flag is set to <see cref="EnabledValue"/>, else <see cref="Off"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="lookup"/> is null.</exception>
    public static SandboxPolicy FromEnvironment(Func<string, string?> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        // Exactly "1". "true", "yes" and "0" all leave the sandbox off: a security mode that
        // guesses at what the host meant is a security mode that can be turned off by a typo in
        // the other direction too.
        return string.Equals(lookup(ResourceLimitRegistry.SandboxVariable), EnabledValue, StringComparison.Ordinal)
            ? On
            : Off;
    }

    /// <summary>
    /// Checks one option against the deny-list.
    /// </summary>
    /// <param name="option">
    /// The option as its FS module spells it: a CLI flag with its dashes, or an environment
    /// variable name. Compared ordinally.
    /// </param>
    /// <param name="value">
    /// The value the caller resolved for it, or <see langword="null"/> for a valueless flag.
    /// </param>
    /// <returns>
    /// The W8112 fault to report and end the run with (severity error, exit 3), or
    /// <see langword="null"/> when the option is allowed. A caller validating several options
    /// collects every non-null result: FS-12 §16 refuses each option on its own, so a host that
    /// passed two denied options is told about both rather than about whichever was read first.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="option"/> is null.</exception>
    public GuardFault? Validate(string option, string? value = null)
    {
        ArgumentNullException.ThrowIfNull(option);

        if (!IsEnabled)
        {
            return null;
        }

        foreach (SandboxDenial row in Rows)
        {
            if (!string.Equals(row.Option, option, StringComparison.Ordinal))
            {
                continue;
            }

            if (row.DeniedValue is not null && !string.Equals(row.DeniedValue, value, StringComparison.Ordinal))
            {
                continue;
            }

            return new GuardFault(
                SecurityWarnings.SandboxOptionDisabled,
                WarningSeverity.Error,
                TerminalCondition.InvalidInput,
                [row.Denied]);
        }

        return null;
    }

    /// <summary>
    /// Holds <see cref="Current"/>, and the one read of the environment behind it.
    /// </summary>
    /// <remarks>
    /// A nested type rather than a static field on <see cref="SandboxPolicy"/> itself: static
    /// field initialisers run in declaration order, so an initialiser that calls
    /// <see cref="FromEnvironment"/> — which returns <see cref="On"/> or <see cref="Off"/> —
    /// caches <see langword="null"/> unless it is written below both of them. Putting it in its
    /// own type makes the order irrelevant instead of load-bearing, and keeps the read lazy:
    /// this type initialises on the first touch of <see cref="Current"/>, by which point
    /// <see cref="SandboxPolicy"/>'s own initialisers have run.
    /// </remarks>
    private static class ProcessPolicy
    {
        internal static readonly SandboxPolicy Value =
            FromEnvironment(static name => Environment.GetEnvironmentVariable(name));
    }
}
