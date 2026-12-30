namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// One project whose code is, or could have been, compiled into a prebuilt native library that a
/// NuGet package brings.
/// </summary>
/// <param name="Name">The project's name, as the package's own notices spell it where they name it.</param>
/// <param name="Version">The version that was found, or empty where the source carries none.</param>
/// <param name="Licence">The SPDX expression of its licence.</param>
/// <param name="In">
/// The platform families (<see cref="PackagedNative.Families"/>) whose library holds it. Empty means
/// that none does, and then the licence is recorded for the reader and polices nothing.
/// </param>
/// <param name="Probes">
/// Texts that are in a library if, and only if, the project is compiled into it. The gate looks for
/// them in the restored package on every run, so a claim that stopped being true is a finding.
/// </param>
/// <param name="Evidence">Where the claim was read from, for a project that leaves no text to look for.</param>
/// <param name="OffListReason">
/// Why a licence outside <c>allowedLicences</c> is in the download all the same. Required exactly
/// then, so that such a licence is named where a reviewer reads the policy.
/// </param>
internal sealed record PackagedPart(
    string Name,
    string Version,
    string Licence,
    IReadOnlyList<string> In,
    IReadOnlyList<string> Probes,
    string Evidence,
    string OffListReason);

/// <summary>
/// A native library that arrives prebuilt inside NuGet packages. The package's own licence says
/// nothing about the projects its library was compiled from, and neither the lock files nor the
/// CycloneDX generator can see them; what is recorded here was read out of the library itself
/// (<c>docs/adr/022-what-the-downloads-contain.md</c>).
/// </summary>
/// <param name="Id">The library's name, and the key of its parts in a bill of materials.</param>
/// <param name="Version">The package version the parts were read at. Another one is a finding.</param>
/// <param name="Packages">The packages that bring the library, one per platform family.</param>
/// <param name="Parts">What is compiled into it, and what was looked for and is not.</param>
/// <param name="Evidence">Where the whole measurement is written down.</param>
internal sealed record PackagedNative(
    string Id,
    string Version,
    IReadOnlyList<string> Packages,
    IReadOnlyList<PackagedPart> Parts,
    string Evidence)
{
    /// <summary>The platform families a runtime identifier belongs to, by its first word.</summary>
    internal static readonly string[] Families = ["linux", "osx", "win"];
}

/// <summary>One library file of a restored package, and which of the recorded probes are in it.</summary>
/// <param name="Library">The <see cref="PackagedNative.Id"/> it was read for.</param>
/// <param name="Family">Its platform family.</param>
/// <param name="File">The package and the path inside it, for a message.</param>
/// <param name="Found">The probes it contains.</param>
internal sealed record NativeImage(string Library, string Family, string File, IReadOnlySet<string> Found);

/// <summary>A restored package that has a native library in it, whether an entry names it or not.</summary>
/// <param name="Id">The package id, in the lock file's casing.</param>
/// <param name="Version">The resolved version.</param>
/// <param name="LockFile">The lock file it was found through.</param>
internal sealed record NativePackage(string Id, string Version, string LockFile);
