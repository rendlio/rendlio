using System.Globalization;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Every diagnostic this tool writes, in one place, each already carrying its <c>FNT0nn</c> code.
/// </summary>
/// <remarks>
/// <para>The arrangement <c>tools/licence-gate</c> (<c>DEP0nn</c>), <c>tools/test-gate</c>
/// (<c>TRN0nn</c>) and the harness (<c>HRN0nn</c>) already use: a message is data, so the README
/// can enumerate the codes and the tests can assert on them without spelling a sentence twice.</para>
/// <para>Paths in a message are repo-relative and forward-slashed wherever the file is inside the
/// repo, so a diagnostic copied out of a CI log reads the same on a developer's box and carries no
/// machine or user name.</para>
/// </remarks>
internal static class Message
{
    /// <summary>The tool's name, as it prefixes usage errors.</summary>
    internal const string Tool = "font-profiles";

    // ---- Unreadable input (FNT001) ----

    internal static string Fnt001CannotRead(string path, string osError) =>
        $"FNT001: cannot read {path}: {osError}";

    internal static string Fnt001CannotWrite(string path, string osError) =>
        $"FNT001: cannot write {path}: {osError}";

    internal static string Fnt001NotJson(string path, string detail) =>
        $"FNT001: {path}: not a font-profile lock file: {detail}";

    internal static string Fnt001NoDirectory(string profile, string path) =>
        $"FNT001: profile '{profile}' is not materialised: no directory at {path}. "
        + "Fetch or bind it first — tools/font-profiles/README.md §Materialising a profile.";

    // ---- Malformed lock (FNT002) ----

    internal static string Fnt002Field(string path, string detail) =>
        $"FNT002: {path}: {detail}";

    internal static string Fnt002Version(string path, int found) =>
        $"FNT002: {path}: schemaVersion {found.ToString(CultureInfo.InvariantCulture)} is unsupported "
        + $"(this build reads {FontLock.SupportedSchemaVersion.ToString(CultureInfo.InvariantCulture)})";

    internal static string Fnt002ProfileMismatch(string path, string declared, string expected) =>
        $"FNT002: {path}: declares profile '{declared}' but sits in the directory of '{expected}'";

    // ---- A profile that may not score (FNT003) ----

    internal static string Fnt003Unregistered(string profile, string lockPath) =>
        $"FNT003: profile '{profile}' is unregistered — {lockPath} records no font. "
        + "FS-13 §2.5 makes a profile a closed set of locked bytes, so nothing may be scored under "
        + "it until the lock is recorded on the rig "
        + "(tools/font-profiles/README.md §Materialising a profile).";

    internal static string Fnt003NoFonts(string profile, string lockPath) =>
        $"FNT003: profile '{profile}' is locked but {lockPath} lists no font — an empty closed set "
        + "renders every workbook in the last-resort face and would report that as fidelity.";

    // ---- The directory does not match the lock (FNT004-FNT006) ----

    internal static string Fnt004Missing(string profile, string file, string directory) =>
        $"FNT004: profile '{profile}': {file} is locked but not in {directory}";

    internal static string Fnt005Mismatch(string profile, string file, string expected, string actual) =>
        $"FNT005: profile '{profile}': {file} does not match the lock — expected sha256 {expected}, "
        + $"read {actual}";

    internal static string Fnt005Size(string profile, string file, long expected, long actual) =>
        $"FNT005: profile '{profile}': {file} does not match the lock — expected "
        + $"{expected.ToString(CultureInfo.InvariantCulture)} bytes, read "
        + $"{actual.ToString(CultureInfo.InvariantCulture)}";

    internal static string Fnt006Undeclared(string profile, string file, string directory) =>
        $"FNT006: profile '{profile}': {directory} holds {file}, which the lock does not declare — "
        + "a profile is a closed set, and a face nobody locked is a face nobody measured";

    // ---- The lock does not satisfy FS-13 §2.5 (FNT007) ----

    internal static string Fnt007MissingFamily(string profile, string family, string lockPath) =>
        $"FNT007: profile '{profile}' requires family '{family}' and no locked file provides it "
        + $"({lockPath})";

    // ---- Usage (FNT008) ----

    internal static string Fnt008UnknownProfile(string name) =>
        $"FNT008: '{name}' is not a font profile. FS-13 §2.5 defines exactly "
        + $"{string.Join(" and ", FontProfile.All)}; a third is an amendment to that section.";

    // ---- Committed records that disagree (FNT009) ----

    internal static string Fnt009SourcesDrift(string profile, string detail) =>
        $"FNT009: profile '{profile}': {FontProfile.SourcesPath(profile)} and "
        + $"{FontProfile.LockPath(profile)} describe different file sets — {detail}";
}
