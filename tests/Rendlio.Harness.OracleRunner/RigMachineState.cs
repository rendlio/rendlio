using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// The machine facts <c>docs/ops/oracle-rig.md</c> §1 registers and every <c>oracle.json</c> sidecar
/// carries — read once, from one place, so the two cannot disagree.
/// </summary>
/// <param name="Machine">The rig, as §1's "Machine name" row records it.</param>
/// <param name="FontDirectory">Where <see cref="FontListHash"/> was taken; printed so a reader can check it.</param>
/// <param name="FontListHash">FS-13 §2.5's font-list hash of that directory.</param>
/// <param name="ResolvedPaletteHash">FS-13 §2.1's hash of the live system colours.</param>
/// <remarks>
/// <strong>One reader, two consumers.</strong> §1's rows and the sidecar's fields are compared to
/// each other at commissioning (<c>docs/ops/oracle-rig.md</c> §7.2 step 4), and a comparison whose
/// two sides are produced by different code is not a cross-check — it is two measurements that will
/// disagree for a reason nobody can attribute. <c>oracle-runner rig-state</c> prints this record so
/// §1 is filled from it; <see cref="ExcelOracleRig"/> puts the same record into every sidecar.
/// </remarks>
internal sealed record RigMachineState(
    string Machine,
    string FontDirectory,
    string FontListHash,
    string ResolvedPaletteHash);

/// <summary>
/// Reads the rig's machine state.
/// </summary>
/// <returns>The machine facts.</returns>
/// <remarks>
/// A delegate so the suite can drive <c>rig-state</c> and its output format on either operating
/// system. The real reader is Windows-only — a font directory and a system palette are the two
/// things a Linux CI runner cannot answer for the rig — but the printing, the exit codes and the
/// wiring are ordinary code and are tested as such.
/// </remarks>
internal delegate RigMachineState MachineStateReader();

/// <summary>
/// The Windows reading of <see cref="RigMachineState"/>.
/// </summary>
/// <remarks>
/// <para><strong>The font list comes from the font DIRECTORY, not the font registry.</strong>
/// <c>HKLM\…\Fonts</c> holds per-face display names — <c>Calibri Bold Italic (TrueType)</c>, six
/// entries for one family — so a hash over them is neither a family list nor anything
/// <c>tools/font-profiles</c> can reproduce. FS-13 §2.5's hash is defined over files, by that
/// project, and <see cref="OracleHashes.FontList"/> delegates to it; this reads the directory that
/// helper expects.</para>
/// <para><strong>The system font directory, and only that one.</strong> Windows also supports
/// per-user fonts under <c>%LOCALAPPDATA%\Microsoft\Windows\Fonts</c>. FS-13 §2.1 requires a
/// dedicated run profile with nothing else installed in it, so the machine-wide directory is the set
/// Excel prints from; naming one directory also keeps this reading identical to what an operator
/// gets from <c>font-profiles hash-list --dir</c>, which takes exactly one. A rig that ever needs
/// per-user fonts is a §2.1 amendment, not a silent second directory here.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsMachineState
{
    /// <summary>The machine-wide font directory — normally <c>C:\Windows\Fonts</c>.</summary>
    internal static string FontDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

    /// <summary>Reads the machine.</summary>
    /// <returns>The machine facts.</returns>
    /// <exception cref="IOException">A font file could not be read.</exception>
    /// <exception cref="InvalidOperationException">A pinned system colour could not be read.</exception>
    internal static RigMachineState Read()
    {
        string fonts = FontDirectory;
        return new RigMachineState(
            Environment.MachineName,
            fonts,
            OracleHashes.FontList(fonts),
            OracleHashes.ResolvedPalette(ResolvedPalette()));
    }

    /// <summary>
    /// The live system colours behind FS-01 §6.7.2's 14 pinned <c>a:sysClr</c> constants, for the
    /// resolved-palette hash FS-13 §2.1 asks each sidecar to carry.
    /// </summary>
    /// <returns>Every name of <see cref="OracleHashes.PalettePins"/> mapped to its sRGB.</returns>
    /// <remarks>
    /// <c>HKCU\Control Panel\Colors</c> holds them as <c>"R G B"</c> decimal triples, which is the
    /// same store the classic <c>GetSysColor</c> surface is backed by and needs no desktop
    /// dependency. The mapping from FS-01's <c>a:sysClr</c> names to the entry names is stated here
    /// rather than derived: the two vocabularies are different (<c>btnFace</c> is <c>ButtonFace</c>,
    /// <c>3dDkShadow</c> is <c>ButtonDkShadow</c>), and guessing at a mapping is exactly what would
    /// make a theme drift invisible.
    /// </remarks>
    internal static Dictionary<string, string> ResolvedPalette()
    {
        (string SysClr, string Entry)[] mapping =
        [
            ("3dDkShadow", "ButtonDkShadow"),
            ("appWorkspace", "AppWorkspace"),
            ("btnFace", "ButtonFace"),
            ("btnShadow", "ButtonShadow"),
            ("captionText", "TitleText"),
            ("grayText", "GrayText"),
            ("highlight", "Hilight"),
            ("hotLight", "HotTrackingColor"),
            ("infoBk", "InfoWindow"),
            ("infoText", "InfoText"),
            ("menuHighlight", "MenuHilight"),
            ("menuText", "MenuText"),
            ("window", "Window"),
            ("windowText", "WindowText"),
        ];

        using RegistryKey? colors = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors");
        var palette = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach ((string sysClr, string entry) in mapping)
        {
            string? triple = colors?.GetValue(entry) as string;
            palette[sysClr] = Rgb(triple)
                ?? throw new InvalidOperationException(
                    $"HKCU\\Control Panel\\Colors carries no readable '{entry}', so the resolved "
                        + $"palette has no value for FS-01 §6.7.2's '{sysClr}'. A partial reading "
                        + "would hash as a different machine (FS-13 §2.1).");
        }

        return palette;
    }

    /// <summary>Turns a <c>"R G B"</c> decimal triple into <c>RRGGBB</c>, or null when it is not one.</summary>
    /// <param name="triple">The registry value.</param>
    /// <returns>Six upper-case hex digits, or null.</returns>
    private static string? Rgb(string? triple)
    {
        if (triple is null)
        {
            return null;
        }

        string[] channels = triple.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (channels.Length != 3)
        {
            return null;
        }

        char[] hex = new char[6];
        for (int index = 0; index < 3; index++)
        {
            if (!byte.TryParse(channels[index], NumberStyles.None, CultureInfo.InvariantCulture, out byte value))
            {
                return null;
            }

            value.TryFormat(hex.AsSpan(index * 2, 2), out _, "X2", CultureInfo.InvariantCulture);
        }

        return new string(hex);
    }
}
