namespace Rendlio.Licensing;

/// <summary>
/// The four inputs FS-15 §4's discovery order reads, as values rather than as ambient process state.
/// </summary>
/// <param name="ExplicitPath">
/// §4 item 1: the path the CLI's <c>--license</c> or the API's licence option named, or
/// <see langword="null"/> when neither did.
/// </param>
/// <param name="EnvironmentValue">
/// §4 item 2: the raw value of <c>RENDLIO_LICENSE</c>, or <see langword="null"/> when it is unset.
/// </param>
/// <param name="WorkingDirectory">
/// §4 item 3's directory, or <see langword="null"/> to skip that probe.
/// </param>
/// <param name="HomeDirectory">
/// §4 item 4's user profile directory — the parent of <c>.rendlio/</c> — or
/// <see langword="null"/> to skip that probe.
/// </param>
/// <remarks>
/// <para>
/// <strong>Why the process is a parameter.</strong> The current directory, the environment block
/// and the home directory are one per process, and discovery is the one part of this module that
/// reads them. Passing them in makes the §4 order testable without a test mutating state its
/// neighbours share — and it is what lets a host that must not read the working directory (a
/// server, a sandbox) say so, rather than this module deciding for it.
/// </para>
/// <para>
/// <strong>Reading them is not the runtime probing FS-00 §9 forbids.</strong> §4 <em>is</em> the
/// specification of what to read, and §11's promise is about the network, hardware identifiers and
/// persisted state — none of which is here. <see cref="FromProcess"/> is the only place in
/// <c>src/Rendlio.Licensing</c> that touches the environment.
/// </para>
/// </remarks>
public sealed record LicenseProbe(
    string? ExplicitPath,
    string? EnvironmentValue,
    string? WorkingDirectory,
    string? HomeDirectory)
{
    /// <summary>FS-15 §4 item 2's environment variable. Family-scoped, per URS Addendum A2.</summary>
    public const string EnvironmentVariable = "RENDLIO_LICENSE";

    /// <summary>
    /// FS-15 §4 item 1's CLI flag — FS-10 §2's <c>--license</c> row.
    /// </summary>
    /// <remarks>
    /// Spelled here rather than in <c>Rendlio.Cli</c> alone, and not because this module parses
    /// argv: it does not. §4 item 1 names the flag, <c>LicenseInfoBlock</c>'s §10 <c>Source:</c>
    /// line prints it, and the CLI's own option table reads it back — so one spelling, in the
    /// module that owns the discovery order. The precedent is <c>ResourceLimits.MaxMemoryFlag</c>,
    /// which is an FS-12 type carrying an FS-10 §2 flag name for the same reason.
    /// </remarks>
    public const string CommandLineOption = "--license";

    /// <summary>
    /// FS-15 §4's licence filename — product-scoped, and the only name the probe list carries.
    /// </summary>
    /// <remarks>
    /// There is no legacy probe beside it, because no licence has ever been minted under an earlier
    /// name (§4). Adding one would be a name that could never be withdrawn from builds already in
    /// the field; <c>Fs15FilenameContractTests</c> guards the document that says so.
    /// </remarks>
    public const string FileName = "Rendlio.Sheets.license";

    /// <summary>
    /// The directory <see cref="FileName"/> sits in under the user profile (§4 item 4).
    /// </summary>
    /// <remarks>
    /// Family-scoped and deliberately not product-scoped: one directory per machine, one file per
    /// product inside it. That is exactly why <see cref="FileName"/> has to carry the product.
    /// </remarks>
    public const string HomeDirectoryName = ".rendlio";

    /// <summary>
    /// The probe this process would run: the environment block, the current working directory and
    /// the user profile directory as they are now.
    /// </summary>
    /// <param name="explicitPath">
    /// §4 item 1's path, or <see langword="null"/> when the caller named none.
    /// </param>
    /// <returns>The probe.</returns>
    /// <remarks>
    /// <see cref="Environment.SpecialFolder.UserProfile"/> rather than a literal <c>~</c>: the
    /// tilde is shell syntax that nothing in .NET expands, and the two platforms disagree about
    /// what it resolves to (<c>$HOME</c> against <c>%USERPROFILE%</c>). It answers the empty string
    /// on a host that has no such directory, which is carried through as
    /// <see langword="null"/> — a probe skipped rather than a probe of the current directory,
    /// which is what <see cref="Path.Combine(string, string)"/> against an empty root would have
    /// produced.
    /// </remarks>
    public static LicenseProbe FromProcess(string? explicitPath = null)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return new LicenseProbe(
            explicitPath,
            Environment.GetEnvironmentVariable(EnvironmentVariable),
            Directory.GetCurrentDirectory(),
            home.Length == 0 ? null : home);
    }
}
