using System.Globalization;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// A directory of this test's own, deleted when the test ends.
/// </summary>
/// <remarks>
/// FS-15 §4's probes read the working directory and the user profile directory, both of which are
/// one per process — so a test that pointed the real ones at a licence would be mutating state its
/// neighbours share, and xUnit runs classes in parallel. <c>LicenseProbe</c> takes the two as
/// values for exactly this reason, and this is what a test hands it.
/// <para>
/// The name carries a GUID because several test runs share one machine's temp directory, and
/// the prefix is short because their <c>TEMP</c> paths are long: a fixed name would be clobbered
/// mid-test by a sibling, and a long one runs into <c>MAX_PATH</c>. Same shape as
/// <c>Rendlio.Harness.Cli.Tests.TempDirectory</c>, which cannot be reached from here.
/// </para>
/// </remarks>
internal sealed class TempDirectory : IDisposable
{
    internal TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "lic-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Path);
    }

    /// <summary>The directory, which exists until this is disposed.</summary>
    internal string Path { get; }

    /// <summary>
    /// Writes a licence into this directory under FS-15 §4's own filename — what items 3 and 4
    /// probe for.
    /// </summary>
    /// <param name="licence">The licence text, without a trailing newline.</param>
    /// <returns>The file's path.</returns>
    internal string WriteLicenceFile(string licence) => Write(LicenseProbe.FileName, licence);

    /// <summary>Writes a file into this directory, ASCII with a trailing LF.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="contents">The text.</param>
    /// <returns>The file's path.</returns>
    /// <remarks>
    /// Bytes rather than a text writer, for the reason <c>LicenseVectorRegeneration</c> gives: a
    /// licence is one ASCII line and the repository is LF everywhere, so neither the encoding nor
    /// the line ending is the platform's to choose.
    /// </remarks>
    internal string Write(string name, string contents)
    {
        string path = System.IO.Path.Combine(Path, name);
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(contents + "\n"));

        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A leaked handle on a temp tree is not worth failing a suite over; the OS reclaims it.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>
/// The clocks FS-15 §5 step 8b is tested against.
/// </summary>
/// <remarks>
/// <para>
/// Not <c>Rendlio.Harness.FakeTimeProvider</c>, which two other suites compile in: that clock is a
/// hand-driven <em>monotonic</em> one with timers, built for FS-12 §8's watchdogs, and it expresses
/// an instant only as an advance from the Unix epoch. §5 step 8b compares a wall-clock instant
/// against <c>iat + 30 days</c>, so what a test needs here is an instant stated outright — and, for
/// the vectors that must not read a clock at all, one that cannot be read.
/// </para>
/// <para>
/// <see cref="Forbidden"/> is the second half and the more interesting one. §6 makes trial expiry
/// the only rule with a clock in it, and a resolver that read <c>UtcNow</c> on every path would
/// pass every assertion about outcomes while quietly making the whole front non-deterministic.
/// A clock that throws is the only way to state "this did not happen" as a test.
/// </para>
/// </remarks>
internal static class LicenseClocks
{
    /// <summary>A clock stopped at one instant.</summary>
    /// <param name="instant">The instant it reads.</param>
    /// <returns>The clock.</returns>
    internal static TimeProvider Fixed(DateTimeOffset instant) => new FixedClock(instant);

    /// <summary>A clock that fails the test if anything reads it.</summary>
    internal static TimeProvider Forbidden { get; } = new ForbiddenClock();

    private sealed class FixedClock(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }

    private sealed class ForbiddenClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            throw new InvalidOperationException(
                "FS-15 §6 permits one clock read in the whole licensing front — §5 step 8b's trial "
                + "check — and this path is not it. A read here is the determinism rule FS-00 §3 R4 "
                + "states, broken somewhere an outcome assertion could never see.");
    }
}
