using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// The 13 feature areas of FS-00 §7 and the id/fixture shapes built from them.
/// The area list is closed: adding one is an FS-00 change, not a tooling change.
/// </summary>
internal static partial class RegistryAreas
{
    /// <summary>Area tokens in the FS-00 §7 order (pipeline order, not alphabetical).</summary>
    internal static readonly IReadOnlyList<string> All =
    [
        "PARSE", "STY", "NUM", "LAY", "CF", "CHT", "IMG", "TXT", "PDF", "PNG", "REC", "LIC", "SEC",
    ];

    /// <summary>Fixture directory reserved for harness self-tests (FS-13); exempt from fixture checks.</summary>
    internal const string HarnessDirectory = "HARNESS";

    /// <summary>The seven milestone tokens of FS-00 §7.</summary>
    internal static readonly IReadOnlyList<string> Milestones = ["M1", "M1S", "M2", "M4", "M5", "M6", "OUT"];

    internal static readonly FrozenSet<string> AllSet = All.ToFrozenSet(StringComparer.Ordinal);

    internal static readonly FrozenSet<string> MilestoneSet = Milestones.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Invariant I3 — the strict registry id shape (max length is checked separately).</summary>
    [GeneratedRegex(
        @"^F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9]+(-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant)]
    internal static partial Regex FeatureId();

    /// <summary>Invariant I8 — `AREA/kebab-name` relative to spec/fixtures/.</summary>
    [GeneratedRegex(
        @"^(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)/[a-z0-9]+(-[a-z0-9]+)*$",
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
