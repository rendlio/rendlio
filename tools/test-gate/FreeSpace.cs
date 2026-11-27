namespace Rendlio.Tools.TestGate;

/// <summary>
/// The precondition on a run's *recording*: whether the volume the results were written to still
/// has room. The one question this tool asks the machine rather than the run.
/// </summary>
/// <remarks>
/// <para><strong>Why a reader of files needs this at all.</strong> RE-1150 observed <c>C:</c> at
/// exactly zero bytes free on a development box mid-gate, recovering to 4.7 GB minutes later with
/// nothing deliberately deleted. Every symptom a full volume produces in this tool is a code that
/// blames the tree: a TRX truncated mid-write is <c>TRN002</c>, one never written is
/// <c>TRN005</c>, one that stopped early is <c>TRN006</c>. None of them is a fact about the
/// repository, and two of them — <c>TRN005</c> above all — are on the side of the retry rule that
/// spends a second whole suite asking the same full volume again. Naming the volume turns that
/// into one refusal that says where to look.</para>
/// <para><strong>The verdict over a results directory is still a property of the run.</strong>
/// This is the one input that is not, and it is deliberately one-directional: it can only add a
/// finding, never remove one, so nothing that read red reads green because of it and no floor is
/// ever recorded on its say-so. What it costs is that replaying an archived results directory on a
/// box that is itself out of space now reddens — correctly, since such a box cannot be trusted to
/// have read the archive whole either, and <c>--min-free-mb 0</c> says so explicitly in a log when
/// a reader disagrees.</para>
/// <para><strong>What it is not.</strong> It is not a guarantee the run had room: a box that
/// passed the floor at the start and filled during the run is exactly the shape RE-1150 saw, and
/// nothing a post-hoc reader can ask answers that. It is a floor on the recording, checked at both
/// ends of the gate path — <c>space</c> before the run, <c>check</c> after it — and the window
/// between them is open by construction.</para>
/// </remarks>
internal static class FreeSpace
{
    /// <summary>One mebibyte, the unit the floor and every message here are expressed in.</summary>
    internal const long BytesPerMebibyte = 1024L * 1024L;

    /// <summary>
    /// The default floor, in mebibytes.
    /// </summary>
    /// <remarks>
    /// A chosen margin with a stated derivation, not a measured requirement — say so rather than
    /// dressing it as arithmetic. What <em>was</em> measured (2026-11-27, this repo): a
    /// solution-wide run's <c>artifacts/test-results</c> holds 29 files and 19.98 MiB, and the
    /// largest variant any gate in this tree leaves behind is 34.54 MiB. What was not measured is
    /// how much the suite writes to the volume's temp while it runs — rendered PDFs and PNGs, obj,
    /// the runner's own spill — so the floor is set ~30× the largest recorded results directory to
    /// cover it rather than derived from it. The upper bound is CI: a GitHub-hosted
    /// <c>ubuntu-latest</c> runner has room in the tens of gigabytes after checkout, restore and
    /// build, so a gibibyte cannot false-red there. Raise it with <c>--min-free-mb</c> on a box
    /// that wants more; <c>--min-free-mb 0</c> switches it off, visibly.
    /// </remarks>
    internal const long DefaultFloorMebibytes = 1024;

    /// <summary>
    /// Bytes available to this user on the volume holding <paramref name="path"/>, or
    /// <see langword="null"/> when the volume cannot be read.
    /// </summary>
    /// <remarks>
    /// The path need not exist — the <c>space</c> command runs against a results directory the gate
    /// path has just deleted — so the walk climbs to the nearest existing ancestor first. Both
    /// halves are platform-sensitive (<c>docs/DEVELOPMENT.md</c> §6 row 2) and the Linux leg is
    /// run on this file: <see cref="DriveInfo(string)"/> reduces its argument to
    /// <see cref="Path.GetPathRoot(string)"/> on Windows, where only a drive root is a volume, and
    /// keeps the path itself on Unix, where the mount containing it is what <c>statvfs</c> answers
    /// for. Handing it the deepest existing directory is what makes one call right on both.
    /// </remarks>
    /// <param name="path">Any path on the volume; need not exist.</param>
    /// <returns>Bytes available, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static long? OnVolumeHolding(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string? directory;
        try
        {
            directory = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        while (directory is not null && !Directory.Exists(directory))
        {
            directory = Path.GetDirectoryName(directory);
        }

        if (string.IsNullOrEmpty(directory))
        {
            return null;
        }

        try
        {
            var volume = new DriveInfo(directory);
            return volume.IsReady ? volume.AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // A UNC results directory, a volume that went away between the two calls, or one this
            // user may not stat. Nothing can be concluded, and a precondition that cannot be
            // evaluated must not invent a verdict — the run's own codes still decide.
            return null;
        }
    }

    /// <summary>
    /// Mebibytes available on the volume holding <paramref name="path"/>, or
    /// <see langword="null"/> when it cannot be read. The measurement, taken once.
    /// </summary>
    /// <remarks>
    /// <para>Truncating division, so a volume holding 1023.9 MiB against a 1024 MiB floor reads as
    /// 1023 and fails: neither the floor nor the line reporting it may round a short volume up
    /// into a passing number.</para>
    /// <para>Once per invocation, and the same number then answers both questions. Free space is
    /// ambient — two consecutive probes of one volume differ, measured at 33075 then 33078 MiB on
    /// the box this was written on — so a caller that probed again for the verdict line could
    /// print a number the floor was never applied to, or pass a volume the floor never saw.</para>
    /// </remarks>
    /// <param name="path">The path whose volume is measured.</param>
    /// <param name="available">The probe, so the suite can drive a volume it does not have.</param>
    /// <returns>Mebibytes available, or null when the volume cannot be read.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static long? Mebibytes(string path, Func<string, long?> available)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(available);

        return available(path) / BytesPerMebibyte;
    }

    /// <summary>
    /// Applies the floor to one measurement.
    /// </summary>
    /// <remarks>
    /// Takes the number rather than the probe, so that the finding and the line <c>space</c> prints
    /// when it passes are about one reading of one volume. <c>0</c> switches the floor off, not the
    /// measurement: <c>space --min-free-mb 0</c> still reports what it read, and says so.
    /// </remarks>
    /// <param name="display">How the measured path is named in the finding — repo-relative.</param>
    /// <param name="mebibytes">What <see cref="Mebibytes"/> read, or null when it read nothing.</param>
    /// <param name="floorMebibytes">The floor; <c>0</c> passes everything.</param>
    /// <returns>The <c>TRN012</c> finding, or null when the volume is above the floor or unreadable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="display"/> is null.</exception>
    internal static string? Finding(string display, long? mebibytes, long floorMebibytes)
    {
        ArgumentNullException.ThrowIfNull(display);

        if (floorMebibytes <= 0 || mebibytes is null)
        {
            return null;
        }

        return mebibytes.Value < floorMebibytes
            ? Message.OutOfSpace(display, mebibytes.Value, floorMebibytes)
            : null;
    }
}
