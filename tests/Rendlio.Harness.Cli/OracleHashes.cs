using System.Security.Cryptography;
using System.Text;
using Rendlio.Tools.FontProfiles;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The two machine-state hashes an <see cref="OracleRecord"/> carries.
/// </summary>
/// <remarks>
/// <para><strong>A hash is only evidence if both ends agree on the bytes.</strong> FS-13 §2.5 says
/// the rig's font list is "hashed into each <c>oracle.json</c>" and FS-13 §2.1 says the export runner
/// "records a hash of the resolved palette in each <c>oracle.json</c> sidecar, so a theme drift is a
/// cross-check failure rather than a re-baseline nobody noticed". Neither states the canonical form,
/// and an unstated one is not a cross-check at all: the rig writes a hash, the registration record
/// (<c>docs/ops/oracle-rig.md</c> §1) holds another taken some other way, and they disagree forever
/// for reasons nobody can see.</para>
/// <para><strong>The font list is <em>not</em> defined here.</strong> It is
/// <see cref="FontListHash"/> in <c>tools/font-profiles</c>, whose own remarks say why: "One helper,
/// so the rig runner and the profile machinery cannot compute it two ways." That project owns FS-13
/// §2.5, it already reaches this one through a project reference, and its
/// <see cref="FontListHash.OfDirectory"/> is documented as the rig side of that section. This class
/// delegates, and <see cref="FontList"/> is the one line that does it — a second form here would be
/// the exact drift the value exists to detect, showing up as a machine change nobody made.</para>
/// <para><strong>The palette hash <em>is</em> defined here</strong>, because nothing else computes
/// it: it is FS-13 §2.1's, over FS-01 §6.7.2's 14 pinned <c>a:sysClr</c> names, and the registry
/// hands those back in whatever order they are asked for. Sorting ordinally makes the digest a
/// function of the SET, which is what "did the machine change" actually asks — and ordinal rather
/// than culture-aware, because the two operating systems this repo gates on carry different ICU
/// builds (<c>docs/DEVELOPMENT.md</c> §6 checklist row 3).</para>
/// <para><strong>Reading the machine is the rig runner's job, not this project's.</strong>
/// <see cref="ResolvedPalette"/> takes the values it is given; <see cref="FontList"/> takes a
/// directory, because that is the shape <c>tools/font-profiles</c> reads and the shape
/// <c>font-profiles hash-list --dir</c> gives an operator. Neither touches the registry.</para>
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
    /// The FS-13 §2.5 font-list hash of a font directory as it is on disk — <em>the</em> form, which
    /// is <c>tools/font-profiles</c>'.
    /// </summary>
    /// <param name="directory">
    /// The directory whose fonts are hashed: on the rig, the machine's installed font directory.
    /// A directory that does not exist lists as empty, which
    /// <see cref="FontListHash.OfDirectory"/> hashes as the empty string.
    /// </param>
    /// <returns>The 64-character lower-case hex digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is null.</exception>
    /// <exception cref="IOException">A font file could not be read.</exception>
    /// <remarks>
    /// <para>One line per FILE — <c>family TAB file TAB sha256</c>, whole lines ordinal-sorted, UTF-8
    /// without a BOM — because that is what <c>tools/font-profiles</c> defines and what
    /// <c>font-profiles hash-list --dir</c> prints. This method is the delegation and nothing more.
    /// An earlier revision of this file hashed <em>family names</em> instead, which agreed with that
    /// helper on no machine holding more than one file per family — that is every machine — while
    /// both were documented as "the FS-13 §2.5 font-list hash".</para>
    /// <para>It reads the directory rather than the Windows font registry for the same reason. The
    /// registry's value names are per-face display names (<c>Calibri Bold Italic (TrueType)</c>), so
    /// a hash over them is neither the family list it would claim to be nor anything the profile
    /// machinery can reproduce. The directory is the artefact both sides can see.</para>
    /// </remarks>
    internal static string FontList(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);

        return FontListHash.OfDirectory(FontDirectory.List(directory));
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
