using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The scratch directory layout every row's <c>workRoot</c> is composed from.
/// </summary>
/// <remarks>
/// <para><b>Windows caps a child process's working directory where .NET does not, and the failure that
/// produces names the one thing that is not wrong.</b>
/// <see cref="Directory.CreateDirectory(string)"/> normalises to the <c>\\?\</c> form and creates a
/// longer directory without complaint, so the directory the reader is sent to look at is there on
/// disk; <c>CreateProcess</c>'s <c>lpCurrentDirectory</c> has no such escape hatch and refuses, and
/// <see cref="System.Diagnostics.Process"/> surfaces that as <c>Win32Exception</c> "The directory name
/// is invalid" quoting the path. Read together the two invite "the per-job directory is never
/// created", and it was created — the launch is what failed.</para>
/// <para><b>This suite reaches that cap on names it already has.</b> The work root is composed out of
/// the row's own C# method name, and those names are this suite's documentation — the longest is 118
/// characters. Measured on Windows 11 against an 87-character <see cref="Path.GetTempPath"/>: seven
/// rows composed a per-job directory over the cap; the two of them that launch a child from it failed
/// (<c>PrivacyTests</c>' publishing row at 264 and <c>CliContractTests</c>' parent-hook row at 260);
/// and <c>AzureStorageRoundTripTests</c>' headline row, which launches the deployed host, landed on
/// exactly 258 — red the moment the process id gains a sixth digit.</para>
/// <para><b>So the row's name is budgeted rather than trusted.</b> A name that fits is used verbatim,
/// which is every row but those seven, and the directories a developer already recognises do not
/// change. One that does not fit is cut to the budget and given a digest of the WHOLE name, so two
/// rows differing only past the cut still get two directories. Nothing here composes a path it could
/// not then launch in, and a temporary directory with no room left to give says so rather than
/// handing back a path that fails four frames deeper.</para>
/// </remarks>
internal static class ScratchPaths
{
    /// <summary>
    /// The longest working directory a child process can be launched in, in characters.
    /// </summary>
    /// <remarks>
    /// <c>MAX_PATH</c> is 260 and <c>lpCurrentDirectory</c> spends the two it does not hand to the
    /// caller on a trailing separator and the terminating NUL. Measured rather than derived: on
    /// Windows 11, a directory of 258 characters starts a process and one of 259 does not, with
    /// <see cref="Directory.Exists(string)"/> true at both. Applied on every platform rather than
    /// behind an OS guard — Linux's own limit is three orders of magnitude away, so the budget never
    /// binds there, and one rule means the Linux gate and the Windows loop lay out the same
    /// directories.
    /// </remarks>
    internal const int MaxWorkingDirectory = 258;

    /// <summary>The directory all of this suite's scratch roots share.</summary>
    private const string Container = "rendlio-worker-tests";

    /// <summary>What a cut name spends on its digest, separator included.</summary>
    private const int DigestWidth = 9;

    /// <summary>
    /// The shortest cut name worth keeping — a readability floor, not a correctness one.
    /// </summary>
    /// <remarks>
    /// Below about this width the prefix stops identifying the row at all, and a suite whose scratch
    /// directories cannot be told apart by eye is the thing this file exists to avoid. It is only ever
    /// reached by a temporary directory past 169 characters, which is worth being told about.
    /// </remarks>
    private const int MinimumPrefix = 16;

    /// <summary>The scratch root for a row, under this process's temporary directory.</summary>
    /// <param name="name">A name unique within the suite; it becomes the directory's.</param>
    /// <returns>The path. Composed, not created.</returns>
    internal static string WorkRoot(string name) =>
        WorkRoot(Path.GetTempPath(), Environment.ProcessId, name);

    /// <summary>The scratch root for a row, under a given temporary directory.</summary>
    /// <param name="temporaryDirectory">Stands in for <see cref="Path.GetTempPath"/>.</param>
    /// <param name="processId">Stands in for <see cref="Environment.ProcessId"/>.</param>
    /// <param name="name">A name unique within the suite; it becomes the directory's.</param>
    /// <returns>The path. Composed, not created.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="temporaryDirectory"/> leaves too little room for any usable name.
    /// </exception>
    internal static string WorkRoot(string temporaryDirectory, int processId, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(temporaryDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // The process id keeps two concurrent `dotnet test` runs on one machine apart without a clock
        // or a random source; the name keeps concurrent rows in one run apart.
        string prefix = Path.Combine(
            temporaryDirectory,
            Container,
            string.Create(CultureInfo.InvariantCulture, $"{processId}-"));

        // What has to fit is not this directory but the per-job one beneath it: `{workRoot}/{jobId}`
        // is the working directory the child is launched in. Reserved off JobMessages.JobId rather
        // than a literal 36, so a suite that ever changes the id changes the budget with it.
        int budget = MaxWorkingDirectory - prefix.Length - 1 - JobMessages.JobId.Length;

        if (budget < MinimumPrefix + DigestWidth)
        {
            throw new InvalidOperationException(NoRoom(temporaryDirectory, budget));
        }

        return prefix + Fit(name, budget);
    }

    /// <summary>The name itself when it fits, and a cut one carrying its own digest when it does not.</summary>
    private static string Fit(string name, int budget) =>
        name.Length <= budget
            ? name
            : string.Concat(name.AsSpan(0, budget - DigestWidth), "-", Digest(name));

    /// <summary>
    /// Eight hex characters of SHA-256 over the whole name.
    /// </summary>
    /// <remarks>
    /// <para>A cryptographic digest and not <see cref="string.GetHashCode()"/>, whose value is
    /// randomised per process: two rows cut to the same prefix would then share a directory on some
    /// runs and not others, which is the flake this file is meant to remove rather than reshape.</para>
    /// <para>And not a GUID, which is what <c>AzuriteFixture.QueueName</c> puts after ITS truncated
    /// slug — because these two names are asked for different things. A queue name needs only to be
    /// unique; a scratch root has to be the SAME path on every run of the same row, or the leftover
    /// delete on the way in stops finding what the previous run left behind and the temporary
    /// directory grows one abandoned tree per row per run.</para>
    /// </remarks>
    private static string Digest(string name) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 4));

    /// <summary>What to go and change, for the one caller that cannot be served.</summary>
    private static string NoRoom(string temporaryDirectory, int budget) =>
        $"'{temporaryDirectory}' leaves {budget.ToString(CultureInfo.InvariantCulture)} characters for "
        + "a row name, and a child process cannot be launched in a working directory longer than "
        + $"{MaxWorkingDirectory.ToString(CultureInfo.InvariantCulture)} characters. "
        + "Point TMP and TEMP at a shorter directory.";
}
