using System.Text;

namespace Rendlio.Licensing;

/// <summary>
/// What FS-15 §4's discovery order produced: the source that matched, and its text when the source
/// could be read.
/// </summary>
/// <param name="Source">The step that matched, or <see cref="LicenseSource.NotFound"/>.</param>
/// <param name="Text">
/// The candidate licence text, or <see langword="null"/> when the source matched but could not be
/// read — FS-15 §17 OPEN-9.
/// </param>
/// <remarks>
/// Three states, not two, and the third is the one §4 does not name: a source that matched and
/// yielded nothing. <c>Source.Kind == None</c> is "no licence" (§4 item 5); a null
/// <see cref="Text"/> with a real source is "that licence is not readable", which OPEN-9 records
/// and <see cref="LicenseReason.Unreadable"/> reports.
/// </remarks>
internal sealed record LicenseCandidate(LicenseSource Source, string? Text);

/// <summary>
/// FS-15 §4's discovery order: at most one licence source, first match wins, no merging.
/// </summary>
/// <remarks>
/// <para>
/// <strong>"First match wins" is about the source, not about success.</strong> A file that is
/// present and unreadable has matched — §4 stops there rather than falling through to the next
/// probe — and the reader learns that from a <see cref="LicenseCandidate"/> with a source and no
/// text. Falling through instead would let a broken <c>./Rendlio.Sheets.license</c> be silently
/// replaced by the one in the home directory, which is merging by another name.
/// </para>
/// <para>
/// <strong>Nothing here decides an outcome.</strong> Whether a candidate is good is §5's, and
/// whether its failure is fatal is §5 step 9's — this type only says where the bytes came from.
/// That separation is what lets the explicit/discovered asymmetry live in one place
/// (<see cref="LicenseSource.IsExplicit"/>) instead of being re-derived at each probe.
/// </para>
/// </remarks>
internal static class LicenseDiscovery
{
    /// <summary>
    /// The prefix FS-15 §4 item 2's heuristic tests for — base64url of a JSON object's opening.
    /// </summary>
    internal const string RawJwsPrefix = "eyJ";

    /// <summary>The number of <c>.</c> characters §4 item 2 requires of a raw JWS.</summary>
    internal const int RawJwsDots = 2;

    /// <summary>
    /// One byte past FS-15 §1's cap — the most this ever reads off disk.
    /// </summary>
    /// <remarks>
    /// The extra byte is what lets §5 step 2 give an oversized file <em>its own</em> verdict:
    /// hand it exactly the cap and a file one byte too large would arrive trimmed to a legal size
    /// and be refused as <c>malformed</c> instead of <c>too-large</c>. Reading no further is what
    /// keeps a hostile <c>./Rendlio.Sheets.license</c> from being a memory attack — the licence is
    /// the one input this engine reads before it has decided anything.
    /// </remarks>
    private const int ReadLimitBytes = LicenseSignatureVerifier.MaximumSizeBytes + 1;

    /// <summary>
    /// Runs FS-15 §4's five steps in order.
    /// </summary>
    /// <param name="probe">The process state §4 reads.</param>
    /// <returns>The candidate, which may carry no source and may carry no text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="probe"/> is null.</exception>
    internal static LicenseCandidate Resolve(LicenseProbe probe)
    {
        ArgumentNullException.ThrowIfNull(probe);

        // Item 1. A path the caller named matches whether or not it is there: the user asked for
        // this file, so its absence is a fact about their invocation rather than a reason to look
        // somewhere else. §17 OPEN-9 records the inference and LicenseReason.Unreadable is what it
        // becomes.
        if (probe.ExplicitPath is { Length: > 0 } explicitPath)
        {
            return new LicenseCandidate(
                LicenseSource.Found(LicenseSourceKind.Explicit, explicitPath),
                Read(explicitPath).Text);
        }

        // Item 2. An empty variable is an unset one — every shell that has ever exported a value it
        // did not have exports the empty string — so it falls through rather than matching a source
        // with nothing in it.
        if (probe.EnvironmentValue is { Length: > 0 } environmentValue)
        {
            return IsRawJws(environmentValue)
                ? new LicenseCandidate(
                    LicenseSource.Found(LicenseSourceKind.Environment, LicenseProbe.EnvironmentVariable),
                    environmentValue)
                : new LicenseCandidate(
                    LicenseSource.Found(LicenseSourceKind.Environment, environmentValue),
                    Read(environmentValue).Text);
        }

        // Items 3 and 4. These two are probes rather than instructions, so a file that is not there
        // is not a match and the order carries on.
        if (Probe(LicenseSourceKind.WorkingDirectory, probe.WorkingDirectory) is { } working)
        {
            return working;
        }

        if (Probe(LicenseSourceKind.HomeDirectory, HomeDirectory(probe)) is { } home)
        {
            return home;
        }

        // Item 5.
        return new LicenseCandidate(LicenseSource.NotFound, Text: null);
    }

    /// <summary>
    /// FS-15 §4 item 2's raw-JWS-versus-path heuristic, exactly as written: the value is a raw JWS
    /// if it starts with <c>eyJ</c>, contains exactly two <c>.</c> characters, and contains no
    /// <c>/</c> or <c>\</c>.
    /// </summary>
    /// <param name="value">The environment variable's value.</param>
    /// <returns><see langword="true"/> when the value is the licence rather than a path to it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// All three clauses are load-bearing, and the third is what makes the rule safe on this
    /// platform: <c>C:\licences\acme.v1.license</c> has two dots and would satisfy the other two
    /// tests the moment a file was named that way. Both separators are excluded rather than the
    /// platform's own, because a value written on one host is read on the other often enough — a
    /// container image built from a Windows checkout, a path in a CI variable — and a heuristic
    /// that changed its mind per platform would be the worst of both.
    /// </para>
    /// <para>
    /// Tested against the value as the environment holds it, not against a trimmed copy. §5 step 2
    /// trims a candidate's ends, but that is the verification algorithm's step and it runs after
    /// this one; a value with a leading space does not start with <c>eyJ</c> and is a path, which
    /// is what §4 says. Repairing it here would be this module deciding what the variable meant.
    /// </para>
    /// </remarks>
    internal static bool IsRawJws(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.StartsWith(RawJwsPrefix, StringComparison.Ordinal)
            && value.AsSpan().Count('.') == RawJwsDots
            && !value.Contains('/', StringComparison.Ordinal)
            && !value.Contains('\\', StringComparison.Ordinal);
    }

    /// <summary>FS-15 §4 item 4's path, or null when the probe has no home directory.</summary>
    /// <param name="probe">The probe.</param>
    /// <returns>The directory holding item 4's file, or null.</returns>
    private static string? HomeDirectory(LicenseProbe probe) =>
        probe.HomeDirectory is { Length: > 0 } home
            ? Path.Combine(home, LicenseProbe.HomeDirectoryName)
            : null;

    /// <summary>
    /// Probes one directory for FS-15 §4's licence filename.
    /// </summary>
    /// <param name="kind">The §4 step this directory belongs to.</param>
    /// <param name="directory">The directory, or null to skip the probe.</param>
    /// <returns>The candidate when the file is present, otherwise null.</returns>
    private static LicenseCandidate? Probe(LicenseSourceKind kind, string? directory)
    {
        if (directory is not { Length: > 0 })
        {
            return null;
        }

        string path = Path.Combine(directory, LicenseProbe.FileName);
        (bool present, string? text) = Read(path);

        return present ? new LicenseCandidate(LicenseSource.Found(kind, path), text) : null;
    }

    /// <summary>
    /// Reads a licence file, bounded, without letting any of the ways it can fail escape.
    /// </summary>
    /// <param name="path">The file to read.</param>
    /// <returns>
    /// Whether the path named something that exists, and its text when that something could be read.
    /// </returns>
    /// <remarks>
    /// <para>
    /// "Not there" and "there and unreadable" are told apart because §4 turns on the first and §5
    /// step 9 on the second: a missing <c>./Rendlio.Sheets.license</c> means carry on down the
    /// order, while one that exists and cannot be opened has matched and is a licence this engine
    /// could not verify.
    /// </para>
    /// <para>
    /// Everything else — a locked file, a permission denial, a path the platform will not accept, a
    /// directory where a file was named — collapses into "present and unreadable", because the
    /// engine's answer to all of them is identical and none of them is worth a bespoke reason. A
    /// directory is deliberately in that set rather than in "not there": <c>--license .</c> is a
    /// user pointing at something, and answering W9001 would tell them nothing.
    /// </para>
    /// </remarks>
    private static (bool Present, string? Text) Read(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            byte[] buffer = new byte[ReadLimitBytes];
            int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

            // UTF-8 rather than ASCII, and with the byte order mark left in place: §1 fixes the
            // format as ASCII, every ASCII file is UTF-8, and a mark or a non-ASCII byte is a file
            // that is not the format §1 fixes — so it should reach a §5 verdict rather than be
            // quietly repaired here. GetString never throws; ill-formed bytes become replacement
            // characters, which are not base64url either.
            return (true, Encoding.UTF8.GetString(buffer, 0, read));
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return (false, null);
        }
        catch (Exception error) when (
            error is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException
                or System.Security.SecurityException)
        {
            return (true, null);
        }
    }
}
