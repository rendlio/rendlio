using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Rendlio.Tools.GenCultures;

/// <summary>
/// The three facts that identify which culture database a snapshot came from: the .NET runtime,
/// the host OS, and the ICU version. They are stamped into the generated file's header.
/// </summary>
/// <remarks>
/// <para>This is the one place the tool deliberately puts machine-specific text into its output,
/// and the reason is the determinism rule that governs the whole snapshot. The committed file is
/// the source of truth; regenerating it on a different OS or ICU version legitimately changes the
/// data, so a reviewer of that diff has to be able to see WHICH database moved. Without the stamp
/// the same diff is indistinguishable from a hand-edit.</para>
/// <para>Nothing here reads the clock, the network, a user name or a file path — the header carries
/// versions, never an identity or a timestamp, so it stays reviewable and stays free of the
/// non-determinism the engine's own rules forbid.</para>
/// </remarks>
internal sealed record Provenance(string Framework, string OperatingSystem, string Icu)
{
    /// <summary>What the header prints when the ICU version cannot be read.</summary>
    internal const string UnknownIcu = "unavailable (NLS mode, or this runtime exposes no version)";

    /// <summary>Captures the running host's provenance.</summary>
    /// <returns>The three version strings.</returns>
    internal static Provenance Capture() => new(
        RuntimeInformation.FrameworkDescription,
        RuntimeInformation.OSDescription,
        IcuVersion());

    /// <summary>
    /// The ICU library version, or <see cref="UnknownIcu"/>.
    /// </summary>
    /// <remarks>
    /// The runtime publishes no supported API for this, so the value is read through the internal
    /// <c>Interop.Globalization.GetICUVersion</c> that <c>System.Private.CoreLib</c> already calls
    /// for its own diagnostics. That is best-effort by construction: an absent or throwing member
    /// yields <see cref="UnknownIcu"/> rather than a failure, because a missing provenance line is
    /// a worse header, not a wrong snapshot. The type name is a compile-time constant, never input.
    /// </remarks>
    private static string IcuVersion()
    {
        // ICU loads lazily on first use, and GetICUVersion answers 0 until it has. Touching a
        // non-invariant culture first is what makes the reading order-independent.
        _ = CultureInfo.GetCultureInfo(CultureTargets.EngineDefaultTag).NumberFormat.NumberDecimalSeparator;

        int packed;
        try
        {
            Type? interop = typeof(CultureInfo).Assembly.GetType("Interop+Globalization");
            MethodInfo? version = interop?.GetMethod(
                "GetICUVersion",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                Type.EmptyTypes);
            if (version?.Invoke(null, null) is not int value)
            {
                return UnknownIcu;
            }

            packed = value;
        }
        catch (TargetInvocationException)
        {
            return UnknownIcu;
        }

        return packed == 0
            ? UnknownIcu
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{(packed >> 24) & 0xFF}.{(packed >> 16) & 0xFF}.{(packed >> 8) & 0xFF}.{packed & 0xFF}");
    }
}
