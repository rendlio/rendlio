using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// The 13 feature areas of FS-00 §7 and the id/fixture shapes built from them.
/// The area list is closed: adding one is an FS-00 change, not a tooling change.
/// </summary>
/// <remarks>
/// Feature-id areas and fixture directories are deliberately NOT the same set. Every feature
/// id is `F-&lt;AREA&gt;-&lt;slug&gt;` over the 13 areas, and the compat-report schema's id
/// pattern says so too. Fixture directories additionally admit two reserved names, each for a
/// fixture *kind* whose input is not a workbook: `HARNESS` (harness self-tests, FS-13) and
/// `IR` (hand-authored display lists, FS-08 — resolves FS-08 OPEN-3).
/// <para>Two further kinds are not directories at all. A *generated* fixture (FS-12 §Fixtures) and
/// an *emitter* fixture (FS-07 §1, §10) both live under an ordinary area and declare themselves by
/// the file they carry where a workbook fixture carries `input.xlsx` — `gen.json` and
/// `input.ir.json` respectively. Both are keyed on that file rather than on a directory because any
/// area may need one — see RegistryValidator's REG004 check and FEATURE-REGISTRY-TOOLING.md §6.5.</para>
/// <para>The fifth is keyed on both: a *licence vector* (FS-15 §15) carries `input.license` and is
/// admitted only under `LIC/`, because a licence is that area's subject and nowhere else's. `LIC/`
/// is not a reserved directory like `IR/` — FS-15 §15 puts watermark workbook fixtures there too —
/// so the slot is an alternative within the area rather than an exemption from it.</para>
/// </remarks>
internal static partial class RegistryAreas
{
    /// <summary>Area tokens in the FS-00 §7 order (pipeline order, not alphabetical).</summary>
    internal static readonly IReadOnlyList<string> All =
    [
        "PARSE", "STY", "NUM", "LAY", "CF", "CHT", "IMG", "TXT", "PDF", "PNG", "REC", "LIC", "SEC",
    ];

    /// <summary>Fixture directory reserved for harness self-tests (FS-13); exempt from fixture checks.</summary>
    internal const string HarnessDirectory = "HARNESS";

    /// <summary>
    /// Fixture directory reserved for IR-kind fixtures (FS-08). Their input *is* IR, so they
    /// carry `expected.ir.json` where a workbook fixture carries `input.xlsx`; every other
    /// fixture check still applies to them.
    /// </summary>
    internal const string IrDirectory = "IR";

    /// <summary>
    /// The feature area whose fixtures may be licence vectors (FS-15 §15) rather than workbooks.
    /// An ordinary area token, not a reserved directory: it appears in <see cref="All"/> like the
    /// other twelve, and the only thing this constant adds is that REG004 knows a `LIC/` directory
    /// may fill its input slot with `input.license`.
    /// </summary>
    internal const string LicenceArea = "LIC";

    /// <summary>Directory names accepted directly under spec/fixtures/ (REG013), excluding HARNESS.</summary>
    internal static readonly FrozenSet<string> FixtureDirectorySet =
        All.Append(IrDirectory).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The seven milestone tokens of FS-00 §7.</summary>
    internal static readonly IReadOnlyList<string> Milestones = ["M1", "M1S", "M2", "M4", "M5", "M6", "OUT"];

    internal static readonly FrozenSet<string> AllSet = All.ToFrozenSet(StringComparer.Ordinal);

    internal static readonly FrozenSet<string> MilestoneSet = Milestones.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Invariant I3 — the strict registry id shape (max length is checked separately).</summary>
    [GeneratedRegex(
        @"^F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9]+(-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant)]
    internal static partial Regex FeatureId();

    /// <summary>
    /// Invariant I8 — `AREA/kebab-name` relative to spec/fixtures/, where AREA is a feature
    /// area or the reserved `IR` directory. `HARNESS` is absent on purpose: harness self-tests
    /// are never listed against a feature.
    /// </summary>
    [GeneratedRegex(
        @"^(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC|IR)/[a-z0-9]+(-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant)]
    internal static partial Regex FixturePath();

    /// <summary>Invariant I6 — the `fs` token shape.</summary>
    [GeneratedRegex(@"^FS-[0-9]{2}$", RegexOptions.CultureInvariant)]
    internal static partial Regex FsToken();

    /// <summary>
    /// REG001 reference scan (§6.4): an id occurrence not preceded by [A-Za-z0-9-], so that
    /// C#-identifier forms (F_LAY_FitToPage) and longer hyphenated words never match.
    /// </summary>
    [GeneratedRegex(
        @"(?<![A-Za-z0-9-])F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9]+(-[a-z0-9]+)*",
        RegexOptions.CultureInvariant)]
    internal static partial Regex FeatureIdReference();

    /// <summary>Maximum id length (invariant I3).</summary>
    internal const int MaxIdLength = 64;

    /// <summary>Maximum title length (invariant I7).</summary>
    internal const int MaxTitleLength = 120;
}
