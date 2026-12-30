using System.Globalization;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The exact failure messages of tools/licence-gate/README.md §5. These strings are the
/// contract: tests assert them verbatim, so a reworded message is a breaking change to the
/// contract, not a tidy-up. Every path is repo-relative with forward slashes.
/// </summary>
internal static class Message
{
    internal const string PolicyRelativePath = "spec/dependency-policy.json";
    internal const string PinsRelativePath = "Directory.Packages.props";

    /// <summary>The policy section every vendored-asset message names, spelled once.</summary>
    internal const string VendoredSection = "vendoredAssets";

    /// <summary>The policy section every native-component message names, spelled once.</summary>
    internal const string NativeSection = "nativeComponents";

    /// <summary>The policy section every message about a prebuilt native library names, spelled once.</summary>
    internal const string PackagedSection = "packagedNatives";

    private const string AdrHint =
        "add the package to " + PolicyRelativePath
        + " with its licence and evidence, and record the licence check in docs/adr/ (FS-00 §5)";

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    // ---- Unreadable input (DEP001) ----

    internal static string Dep001CannotRead(string path, string osError) =>
        $"DEP001: cannot read {path}: {osError}";

    /// <summary>
    /// The one DEP001 that is not about reading. <c>sbom-merge</c> is the only verb that writes, and
    /// a write that fails for a permission or disk reason must not be announced as a read that did
    /// not: the file it names is on disk and readable, and the operator would go looking at the
    /// wrong thing.
    /// </summary>
    internal static string Dep001CannotWrite(string path, string osError) =>
        $"DEP001: cannot write {path}: {osError}";

    internal static string Dep001LockVersion(string path, string version) =>
        $"DEP001: {path}: lock file version {version} is unsupported (this tool implements 1 and 2)";

    internal static string Dep001LockShape(string path, string detail) =>
        $"DEP001: {path}: not a NuGet lock file: {detail}";

    internal static string Dep001NoPinsFile() =>
        $"DEP001: {PinsRelativePath} not found — central package management is repo-wide "
        + "(ManagePackageVersionsCentrally), so the pin surface the gate polices has gone missing";

    internal static string Dep001NoLockFiles() =>
        "DEP001: no packages.lock.json found anywhere in the repo — "
        + "RestorePackagesWithLockFile is repo-wide (Directory.Build.props), so the gate would be vacuous";

    internal static string Dep001ManifestShape(string path, string detail) =>
        $"DEP001: {path}: not a vendored-asset manifest: {detail}";

    internal static string Dep001SbomShape(string path, string detail) =>
        $"DEP001: {path}: not a CycloneDX document: {detail}";

    internal static string Dep001CargoLockShape(string path, string detail) =>
        $"DEP001: {path}: not a Cargo lock file: {detail}";

    internal static string Dep001CrateLicencesShape(string path, string detail) =>
        $"DEP001: {path}: not a crate-licence snapshot: {detail}";

    // ---- Malformed policy (DEP002) ----

    internal static string Dep002Json(string detail) => $"DEP002: {PolicyRelativePath}: invalid JSON: {detail}";

    internal static string Dep002Version(string value) =>
        $"DEP002: {PolicyRelativePath}: version {value} is unsupported (this tool implements version 1)";

    internal static string Dep002MissingField(string field) =>
        $"DEP002: {PolicyRelativePath}: missing or empty required field '{field}'";

    internal static string Dep002UnknownField(string field, string allowed) =>
        $"DEP002: {PolicyRelativePath}: unknown field '{field}' (allowed: {allowed})";

    internal static string Dep002BadList(string field) =>
        $"DEP002: {PolicyRelativePath}: '{field}' must be an array of non-empty strings";

    internal static string Dep002EntryMissingField(string section, string id, string field) =>
        $"DEP002: {PolicyRelativePath}: {section} '{id}': missing or empty required field '{field}'";

    internal static string Dep002EntryUnknownField(string section, string id, string field, string allowed) =>
        $"DEP002: {PolicyRelativePath}: {section} '{id}': unknown field '{field}' (allowed: {allowed})";

    internal static string Dep002Restriction(string id, string value) =>
        $"DEP002: {PolicyRelativePath}: packages '{id}': restriction '{value}' is not one of "
        + "none, not-in-src, projects-only";

    internal static string Dep002ProjectsRequired(string id) =>
        $"DEP002: {PolicyRelativePath}: packages '{id}': restriction projects-only requires a non-empty "
        + "'projects' list of repo-relative project directories";

    internal static string Dep002ProjectsUnexpected(string id, string restriction) =>
        $"DEP002: {PolicyRelativePath}: packages '{id}': 'projects' is only meaningful with restriction "
        + $"projects-only (this entry is {restriction})";

    internal static string Dep002Duplicate(string section, string id) =>
        $"DEP002: {PolicyRelativePath}: {section} lists '{id}' twice "
        + "(compared case-insensitively — NuGet's rule for a package id, applied to every section "
        + "so one policy file has one notion of sameness)";

    internal static string Dep002BadCrate(string id, string crate) =>
        $"DEP002: {PolicyRelativePath}: {NativeSection} '{id}': crate '{crate}' is not an object with "
        + "'name', 'version' and 'licence' — every crate a native component links is attested by "
        + "name, exact version and the one licence alternative Rendlio relies on";

    internal static string Dep002BadLinked(string id, string crate) =>
        $"DEP002: {PolicyRelativePath}: {NativeSection} '{id}': crate '{crate}': 'linked' may only be false — "
        + "it marks the crates that no shipped library contains, and every other crate ships";

    internal static string Dep002BadFamily(string part, string family) =>
        $"DEP002: {PolicyRelativePath}: {PackagedSection} '{part}': '{family}' is not a platform family "
        + $"({string.Join(", ", PackagedNative.Families)})";

    internal static string Dep002OutOfOrder(string section, string id, string predecessor) =>
        $"DEP002: {PolicyRelativePath}: {section} '{id}' is out of order (must precede '{predecessor}') — "
        + "entries are listed in ordinal order by id so a diff shows one added line";

    // ---- Policy violations (DEP003-DEP009) ----

    internal static string Dep003(string file, string id, string version) =>
        $"DEP003: {file}: '{id}' {version} has no entry in {PolicyRelativePath} — {AdrHint}";

    internal static string Dep003Pinned(string id, string version) =>
        $"DEP003: {PinsRelativePath}: '{id}' {version} is pinned but has no entry in {PolicyRelativePath} — "
        + AdrHint;

    // The tail cites FS-00 §5 rather than restating its list, because the list is already in the
    // message: `allowed` is the committed allowedLicences, and a second hardcoded spelling of it
    // went stale the moment ADR-016 added CC0-1.0 — telling a reader the policy "permits MIT /
    // Apache-2.0 / BSD / OFL only" over a parenthesis that says otherwise.
    internal static string Dep004(string file, string id, string version, string licence, string allowed) =>
        $"DEP004: {file}: '{id}' {version}: licence '{licence}' is not in the allowed list ({allowed}) — "
        + "FS-00 §5 is the policy and docs/adr/ is where an addition to it is argued";

    internal static string Dep004Vendored(string id, string licence, string allowed) =>
        $"DEP004: {PolicyRelativePath}: {VendoredSection} '{id}': licence '{licence}' is not in the allowed "
        + $"list ({allowed}) — FS-00 §5 is the policy and docs/adr/ is where an addition to it is argued";

    internal static string Dep005Package(string file, string id, string version, string licence, string pattern) =>
        $"DEP005: {file}: '{id}' {version}: licence '{licence}' matches banned family '{pattern}' — "
        + "FS-00 §5 bans GPL/AGPL/LGPL and closed-source licences outright";

    internal static string Dep005Vendored(string id, string licence, string pattern) =>
        $"DEP005: {PolicyRelativePath}: {VendoredSection} '{id}': licence '{licence}' matches banned family "
        + $"'{pattern}' — FS-00 §5 bans GPL/AGPL/LGPL and closed-source licences outright";

    internal static string Dep005AllowList(string licence, string pattern) =>
        $"DEP005: {PolicyRelativePath}: allowedLicences contains '{licence}', which matches banned family "
        + $"'{pattern}' — the allowed list may not be widened to a licence FS-00 §5 bans";

    internal static string Dep006(string file, string id, string pattern) =>
        $"DEP006: {file}: package id '{id}' matches banned pattern '{pattern}' — "
        + "FS-00 §5 bans iText and HyperFormula by name and GPL-family packages outright";

    internal static string Dep007(string file, string id, string version, string project) =>
        $"DEP007: {file}: '{id}' {version} is restricted to not-in-src but appears in the dependency graph of "
        + $"{project} — nothing that ships to a consumer may depend on it";

    internal static string Dep008(string file, string id, string version, string project, string allowed) =>
        $"DEP008: {file}: '{id}' {version} is restricted to {allowed} but appears in the dependency graph of "
        + $"{project}";

    internal static string Dep009(string file, string tool, string id, string project, bool inSrc) =>
        $"DEP009: {file}: '{id}' makes CI-only tool {tool} a NuGet dependency of {project}"
        + (inSrc ? " — a src/ project, so it would ship to consumers" : "")
        + $" — {tool} is invoked by the pipeline only, never referenced";

    internal static string Dep009PolicyEntry(string tool, string id) =>
        $"DEP009: {PolicyRelativePath}: packages lists '{id}', which matches CI-only tool {tool} — "
        + "a CI-only tool is invoked by the pipeline, never taken as a dependency, so it has no packages entry";

    // ---- Policy hygiene and cross-checks (DEP010-DEP013) ----

    internal static string Dep010(string id) =>
        $"DEP010: {PolicyRelativePath}: '{id}' is neither resolved in any packages.lock.json nor pinned in "
        + $"{PinsRelativePath} — remove the entry so the policy stays a mirror of the real graph";

    internal static string Dep011(string file, string id, string version, string recorded, string observed) =>
        $"DEP011: {file}: '{id}' {version}: {PolicyRelativePath} records licence '{recorded}' but the restored "
        + $"package declares '{observed}' — the package was relicensed, or the entry is wrong";

    internal static string Dep011Vendored(string manifest, string id, string path, string recorded, string observed) =>
        $"DEP011: {manifest}: '{path}': {PolicyRelativePath} records licence '{recorded}' for {VendoredSection} "
        + $"'{id}' but the manifest row declares '{observed}' — the SBOM carries the row's licence, so the two "
        + "records may not disagree";

    internal static string Dep012(string file, string id, string version) =>
        $"DEP012: {file}: '{id}' {version}: the restored package declares no licence at all (no SPDX expression, "
        + "no licence file, no licence URL) — it cannot satisfy FS-00 §5 and must not be a dependency";

    internal static string Dep013(string file, string id, string version) =>
        $"DEP013: {file}: '{id}' {version} is not in the local NuGet cache, so its licence could not be "
        + "cross-checked against the policy (--require-nuspec) — run a full restore first";

    // ---- Vendored non-NuGet components (DEP014-DEP016) ----

    internal static string Dep014(string id, string path) =>
        $"DEP014: {PolicyRelativePath}: {VendoredSection} '{id}': declared path '{path}' is not in the tree — "
        + "paths are compared byte-for-byte, so a difference of case counts (the CI runner's filesystem is "
        + "case-sensitive and this one is not)";

    internal static string Dep015(string path, string extensions) =>
        $"DEP015: {path}: no {VendoredSection} entry in {PolicyRelativePath} declares this file — a vendored "
        + $"{extensions} under src/ is a third-party component that ships, so it needs its licence, its "
        + "evidence and the ADR that recorded it (docs/DEVELOPMENT.md §5)";

    internal static string Dep016NoRow(string id, string path, string manifest) =>
        $"DEP016: {PolicyRelativePath}: {VendoredSection} '{id}': declared path '{path}' has no row in "
        + $"{manifest} — the manifest is where the SBOM reads the hash and the provenance, so a path it does "
        + "not carry reaches no bill of materials";

    internal static string Dep016NoPath(string manifest, string id, string path) =>
        $"DEP016: {manifest}: '{id}' records '{path}', which its {PolicyRelativePath} entry does not declare — "
        + "the policy and the manifest must describe the same files or the gate and the SBOM disagree about "
        + "what is vendored";

    // ---- Native components and their crate trees (DEP017-DEP018, plus the shared codes) ----

    internal static string Dep003Crate(string lockFile, string id, string crate, string version) =>
        $"DEP003: {lockFile}: crate '{crate}' {version} is resolved by {NativeSection} '{id}' and has no "
        + $"attestation in {PolicyRelativePath} — every crate that links into a shipped native library "
        + "needs its licence recorded, and the licence check recorded in docs/adr/ (FS-00 §5)";

    internal static string Dep004Native(string id, string licence, string allowed) =>
        $"DEP004: {PolicyRelativePath}: {NativeSection} '{id}': licence '{licence}' is not in the allowed "
        + $"list ({allowed}) — FS-00 §5 is the policy and docs/adr/ is where an addition to it is argued";

    internal static string Dep004Crate(string id, string crate, string version, string licence, string allowed) =>
        $"DEP004: {PolicyRelativePath}: {NativeSection} '{id}': crate '{crate}' {version} relies on "
        + $"'{licence}', which is not in the allowed list ({allowed}) — FS-00 §5 is the policy and "
        + "docs/adr/ is where an addition to it is argued";

    internal static string Dep005Native(string id, string licence, string pattern) =>
        $"DEP005: {PolicyRelativePath}: {NativeSection} '{id}': licence '{licence}' matches banned family "
        + $"'{pattern}' — FS-00 §5 bans GPL/AGPL/LGPL and closed-source licences outright";

    internal static string Dep005Crate(string id, string crate, string version, string licence, string pattern) =>
        $"DEP005: {PolicyRelativePath}: {NativeSection} '{id}': crate '{crate}' {version} relies on "
        + $"'{licence}', which matches banned family '{pattern}' — FS-00 §5 bans GPL/AGPL/LGPL and "
        + "closed-source licences outright";

    internal static string Dep010Crate(string id, string crate, string version, string lockFile) =>
        $"DEP010: {PolicyRelativePath}: {NativeSection} '{id}' attests crate '{crate}' {version}, which "
        + $"{lockFile} does not resolve — remove the row so the attestation stays a mirror of the locked tree";

    internal static string Dep011Crate(
        string snapshot,
        string id,
        string crate,
        string version,
        string recorded,
        string observed) =>
        $"DEP011: {snapshot}: {NativeSection} '{id}': crate '{crate}' {version}: {PolicyRelativePath} "
        + $"records licence '{recorded}' but the crate declares '{observed}' — the crate was relicensed, "
        + "or the attestation is wrong";

    internal static string Dep012Crate(string snapshot, string id, string crate, string version) =>
        $"DEP012: {snapshot}: {NativeSection} '{id}': crate '{crate}' {version} declares no licence "
        + "expression at all — it cannot satisfy FS-00 §5 under any attestation and must not be in the tree";

    internal static string Dep017(string lockFile) =>
        $"DEP017: {lockFile}: no {NativeSection} entry in {PolicyRelativePath} names this lock file — a "
        + "crate tree in this repo is built and shipped as a native library (FS-11 §5, FS-12 §15.1), so "
        + "it needs its upstream pin, its licence, its evidence and an attestation for every crate it "
        + "resolves (docs/DEVELOPMENT.md §5)";

    internal static string Dep018NoRow(string lockFile, string id, string crate, string version, string snapshot) =>
        $"DEP018: {lockFile}: {NativeSection} '{id}' resolves crate '{crate}' {version}, which has no row "
        + $"in {snapshot} — the snapshot is what an attestation is cross-checked against, so a crate "
        + "missing from it is a crate whose own licence nothing read";

    internal static string Dep018NoCrate(string snapshot, string id, string crate, string version, string lockFile) =>
        $"DEP018: {snapshot}: {NativeSection} '{id}' records crate '{crate}' {version}, which {lockFile} "
        + "does not resolve — the snapshot is stale, so the cross-check it feeds is describing a tree that "
        + "is not the one being built";

    // ---- What the downloads contain (DEP019-DEP020, plus the shared codes) ----

    internal static string Dep004Packaged(string library, string part, string licence, string allowed) =>
        $"DEP004: {PolicyRelativePath}: {PackagedSection} '{library}': '{part}' is compiled in under "
        + $"'{licence}', which is not in the allowed list ({allowed}) — say in its offListReason why it is in "
        + "the download all the same, or leave the package (FS-00 §5)";

    internal static string Dep005Packaged(string library, string part, string licence, string pattern) =>
        $"DEP005: {PolicyRelativePath}: {PackagedSection} '{library}': '{part}' is compiled in under "
        + $"'{licence}', which matches banned family '{pattern}' — FS-00 §5 bans GPL/AGPL/LGPL and "
        + "closed-source licences outright";

    internal static string Dep019Present(string library, string part, string file, string probe) =>
        $"DEP019: {PolicyRelativePath}: {PackagedSection} '{library}' records that '{part}' is not in "
        + $"{file}, and that file contains '{probe.TrimEnd('\0')}' — measure it again (docs/adr/022)";

    internal static string Dep019Absent(string library, string part, string family) =>
        $"DEP019: {PolicyRelativePath}: {PackagedSection} '{library}' records '{part}' for {family}, and no "
        + $"{family} library of the package contains any of its texts — measure it again (docs/adr/022)";

    internal static string Dep019Asset(string sbom, string path, string package) =>
        $"DEP019: {sbom}: '{path}' lies under src/ and is nowhere in {package} — a file that is vendored to "
        + "ship and does not ship is either not embedded any more or not needed";

    internal static string Dep019Package(string sbom, string id, string package) =>
        $"DEP019: {sbom}: {package} carries files of '{id}', which the list does not name";

    internal static string Dep019Library(string sbom, string id, string rid, string package) =>
        $"DEP019: {sbom}: {package} has no '{id}' library for {rid}, and {PolicyRelativePath} says it ships there";

    internal static string Dep019Crate(string sbom, string id, string crate, string rid) =>
        $"DEP019: {sbom}: crate '{crate}' is marked as not linked in {PolicyRelativePath}, and the '{id}' "
        + $"library for {rid} names its source files";

    internal static string Dep020(string lockFile, string id, string version) =>
        $"DEP020: {lockFile}: '{id}' {version} brings a prebuilt native library, and no {PackagedSection} entry "
        + $"in {PolicyRelativePath} says what it is compiled from — the package's own licence does not cover "
        + "that (docs/adr/022)";

    internal static string Dep020Version(string lockFile, string id, string version, string library, string measured) =>
        $"DEP020: {lockFile}: '{id}' {version} is resolved, and {PackagedSection} '{library}' was measured at "
        + $"{measured} — measure the new library before it ships (docs/adr/022)";

    // ---- Summaries (stdout) ----

    internal static string Clean(
        int packages,
        int projects,
        int crossChecked,
        int vendored,
        int crates,
        int libraries) =>
        $"licence-gate: dependency policy clean — {N(packages)} packages across {N(projects)} projects, "
        + $"{N(crossChecked)} nuspec licences cross-checked, {N(vendored)} vendored files declared, "
        + $"{N(crates)} native crates attested, {N(libraries)} prebuilt libraries read, 0 errors";

    internal static string Violated(int errors) =>
        $"licence-gate: {N(errors)} error(s) — dependency policy violated";

    internal static string Unreadable(int errors) =>
        $"licence-gate: {N(errors)} error(s) — an input could not be read, so no verdict was reached";

    internal static string SelfTestScenario(string name, bool passed, string expected, string actual) =>
        passed
            ? $"  ok    {name} -> {expected}"
            : $"  FAIL  {name} -> expected {expected}, got {actual}";

    internal static string SelfTestPassed(int scenarios) =>
        $"licence-gate: self-test passed — {N(scenarios)} scenarios, every deliberate violation was caught";

    internal static string SelfTestFailed(int failed, int scenarios) =>
        $"licence-gate: self-test FAILED — {N(failed)} of {N(scenarios)} scenarios did not produce the "
        + "expected findings";

    internal static string SbomMerged(int components, int files, int native, int crates, int parts, string sbom) =>
        $"licence-gate: merged {N(components)} vendored component(s), {N(files)} file(s), "
        + $"{N(native)} native component(s), {N(crates)} crate(s), {N(parts)} part(s) of prebuilt libraries, "
        + $"into {sbom}";

    internal static string SbomLeftOut(int packages, int files, int crates, string package) =>
        $"licence-gate: left out what {package} does not contain: {N(packages)} package(s), {N(files)} file(s), "
        + $"{N(crates)} crate(s)";

    // ---- Usage errors (exit 3) ----

    internal static string UsageUnknownVerb(string verb) =>
        $"usage: unknown verb '{verb}' (expected check, self-test or sbom-merge)";

    internal static string UsageSbomRequired() =>
        "usage: sbom-merge requires --sbom <path to the CycloneDX json the vendored and native components "
        + "are merged into>";

    internal static string UsageSbomUnexpected(string verb) =>
        $"usage: --sbom is only meaningful with the sbom-merge verb (this run is {verb})";

    internal static string UsageReleaseUnexpected() =>
        "usage: --package, --self-contained and the --image-… options describe a finished release and need "
        + "sbom-merge, the others only beside --package";

    internal static string UsageImageIncomplete() =>
        "usage: --image-files, --image-runtimes and --image-base go together";

    internal static string UsageSelfContained(string value) =>
        $"usage: --self-contained takes <rid>=<path to its .runtimeconfig.json>, not '{value}'";

    internal static string UsageMissingValue(string option) => $"usage: {option} requires a value";

    internal static string UsageNoRepoRoot(string cwd) =>
        $"usage: could not locate repo root (no {PolicyRelativePath} above {cwd}) — pass --repo-root";

    internal static string UsageNuspecFlagsConflict() =>
        "usage: --require-nuspec and --no-nuspec-check are mutually exclusive";
}
