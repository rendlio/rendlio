using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The two machine-state hashes an <see cref="OracleRecord"/> carries, and the canonical text each
/// is taken over.
/// </summary>
/// <remarks>
/// <para><strong>A hash is only evidence if both ends agree on the bytes.</strong> FS-13 §2.5 says
/// the rig's font list is "hashed into each <c>oracle.json</c>" and FS-13 §2.1 says the export runner
/// "records a hash of the resolved palette in each <c>oracle.json</c> sidecar, so a theme drift is a
/// cross-check failure rather than a re-baseline nobody noticed". Neither states the canonical form,
/// and an unstated one is not a cross-check at all: the rig writes a hash, the registration record
/// (<c>docs/ops/oracle-rig.md</c> §1) holds another taken some other way, and they disagree forever
/// for reasons nobody can see. The forms below are therefore stated here, tested, and cited from
/// FS-13 §2.2 — one definition, two readers.</para>
/// <para><strong>Sorted, not as enumerated.</strong> Windows enumerates installed fonts in an order
/// that is not specified and that a font install perturbs; the registry hands back the system colours
/// in whatever order they are asked for. Sorting ordinally makes the hash a function of the SET,
/// which is what "did the machine change" actually asks — and ordinal rather than culture-aware,
/// because the two operating systems this repo gates on carry different ICU builds
/// (<c>docs/DEVELOPMENT.md</c> §6 checklist row 3).</para>
/// <para><strong>No clock, no I/O.</strong> Both take the values they are given. Reading the font
/// list off a machine and the palette out of the registry is the Windows-only rig runner's job; this
/// project never touches either, which is what lets the canonical form be tested on Linux.</para>
/// </remarks>
internal static class OracleHashes
{
    /// <summary>Length of a lower-case hex SHA-256 — what every hash field in a sidecar is.</summary>
    internal const int HashLength = 64;

    /// <summary>
    /// The 14 <c>a:sysClr</c> names FS-01 §6.7.2 pins, in ordinal order — exactly the names the
    /// palette hash covers.
    /// </summary>
    /// <remarks>
    /// The set is FS-01 §6.7.2's pinned table, which is the whole point of recording the hash: those
    /// constants are the Windows 11 light-theme palette (FS-13 §2.1), and a rig whose live palette
    /// stops resolving to them has invalidated every baseline that touches a theme colour. Ordinal
    /// order rather than the FS's table layout, which is a three-column reading order and would make
    /// the canonical text depend on how a markdown table happens to be laid out.
    /// </remarks>
    internal static readonly string[] PalettePins =
    [
        "3dDkShadow",
        "appWorkspace",
        "btnFace",
        "btnShadow",
        "captionText",
        "grayText",
        "highlight",
        "hotLight",
        "infoBk",
        "infoText",
        "menuHighlight",
        "menuText",
        "window",
        "windowText",
    ];

    /// <summary>
    /// The FS-13 §2.5 font-list hash: SHA-256 over the installed family names, trimmed, de-duplicated,
    /// ordinal-sorted, one per line, LF-separated, UTF-8, with a trailing newline.
    /// </summary>
    /// <param name="families">The family names installed on the rig, in any order.</param>
    /// <returns>The 64-character lower-case hex digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="families"/> is null.</exception>
    /// <exception cref="ArgumentException">No family name survives trimming.</exception>
    /// <remarks>
    /// The trailing newline is stated so that the text is a whole number of lines: without it, a
    /// one-family machine and the same machine described by a tool that appends one would hash
    /// differently. Empty is refused rather than hashed — the SHA-256 of the empty string is a
    /// perfectly good-looking hash, and a rig that reported no fonts at all would record it and
    /// cross-check clean against the next machine that also failed to enumerate.
    /// </remarks>
    internal static string FontList(IEnumerable<string> families)
    {
        ArgumentNullException.ThrowIfNull(families);

        string[] canonical =
        [
            .. families
                .Where(static family => family is not null)
                .Select(static family => family.Trim())
                .Where(static family => family.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        if (canonical.Length == 0)
        {
            throw new ArgumentException(
                "A font-list hash over no families would be the hash of the empty string, which is "
                    + "indistinguishable from a rig that failed to enumerate its fonts (FS-13 §2.5).",
                nameof(families));
        }

        return Hash(string.Join('\n', canonical) + "\n");
    }

    /// <summary>
    /// The resolved-palette hash of FS-13 §2.1: SHA-256 over the 14 <c>a:sysClr</c> names of FS-01
    /// §6.7.2, ordinal-sorted, each written <c>name=RRGGBB</c> in upper-case hex, LF-separated, UTF-8,
    /// with a trailing newline.
    /// </summary>
    /// <param name="palette">Every name of <see cref="PalettePins"/> mapped to its resolved sRGB.</param>
    /// <returns>The 64-character lower-case hex digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="palette"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A pinned name is missing, an extra name is present, or a value is not six hex digits.
    /// </exception>
    /// <remarks>
    /// All fourteen or none. A hash over "whichever names this reader managed to resolve" would move
    /// when the reader changed rather than when the machine did, and the fourteen are exactly the
    /// constants FS-01 §6.7.2 pins — a subset would leave the unpinned ones drifting silently, which
    /// is the failure this hash exists to make visible. Values are upper-cased so that a reader that
    /// reports <c>f0f0f0</c> and one that reports <c>F0F0F0</c> hash the same machine to the same
    /// digest; FS-01 §6.7.2 writes them upper-case.
    /// </remarks>
    internal static string ResolvedPalette(IReadOnlyDictionary<string, string> palette)
    {
        ArgumentNullException.ThrowIfNull(palette);

        var lines = new List<string>(PalettePins.Length);
        foreach (string name in PalettePins)
        {
            if (!palette.TryGetValue(name, out string? value))
            {
                throw new ArgumentException(
                    $"The resolved palette does not carry '{name}'. FS-01 §6.7.2 pins 14 `a:sysClr` "
                        + "names and the hash covers all of them, so a partial reading is not a "
                        + "smaller hash — it is a different machine's.",
                    nameof(palette));
            }

            lines.Add(name + "=" + Rgb(name, value));
        }

        foreach (string name in palette.Keys.Order(StringComparer.Ordinal))
        {
            if (!PalettePins.Contains(name, StringComparer.Ordinal))
            {
                throw new ArgumentException(
                    $"The resolved palette carries '{name}', which is not one of FS-01 §6.7.2's 14 "
                        + "pinned `a:sysClr` names. Hashing it would make the digest depend on what "
                        + "the reader chose to collect.",
                    nameof(palette));
            }
        }

        return Hash(string.Join('\n', lines) + "\n");
    }

    /// <summary>Whether a string is a lower-case hex SHA-256 — the shape every hash field carries.</summary>
    /// <param name="hash">The candidate.</param>
    /// <returns><see langword="true"/> when it is 64 lower-case hex characters.</returns>
    internal static bool IsHash(string? hash) =>
        hash is { Length: HashLength }
        && hash.All(static character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');

    private static string Rgb(string name, string? value)
    {
        if (value is null || value.Length != 6 || !value.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException(
                $"The resolved palette maps '{name}' to '{value ?? "null"}', which is not six hex "
                    + "digits. FS-01 §6.7.2 states every one of these as an RRGGBB sRGB triple.",
                nameof(value));
        }

        return value.ToUpperInvariant();
    }

    private static string Hash(string canonical) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
}
