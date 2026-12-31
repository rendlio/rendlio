using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The first batch's record, held to being the whole source of a rebuilt sidecar.
/// </summary>
/// <remarks>
/// <para>The record and its summary are unpublished corpus-intake records this repository does not
/// carry, so the tests that read them are skipped; the ones over the rebuild script still run.</para>
/// <para><c>corpus/</c> is git-ignored (FS-13 §1.1), so the Apache POI mirror exists only in the
/// working copy that last wrote it and <c>poi-batch-1.json</c> is all that survives a removed
/// worktree. RE-668 proved that is enough for the bytes — 328 of 328 rebuilt and re-hashed — and
/// three sidecar fields the record did not carry were composed by the rebuild instead: <c>title</c>
/// off the source file name, <c>notes</c> in the script, and <c>addedDate</c> from a parameter.</para>
/// <para><strong>Why that is worth a test rather than a comment.</strong> Nothing downstream can see
/// a wrong value. <c>harness validate</c> checks the id, the hash, the size class, the locale, the
/// tags and the permission reference; for <c>addedDate</c> it checks only that the value parses as a
/// date. So a rebuild run after a batch intaken on another day restamps 328 entries' provenance and
/// exits 0, and every gate this repo has agrees with it. A derived field is only as good as the
/// derivation, and the derivation is only ever checked by whoever is reading the script.</para>
/// <para>The rule these assertions hold is therefore not "the three fields are present" but the one
/// that survives the sidecar schema growing: <em>every</em> §1.3 field is either stated by the record
/// or is a constant of this batch that the rebuild names, and nothing is composed from something
/// else.</para>
/// </remarks>
public sealed class PoiBatchRecordTests
{
    private const string Rebuild = "tools/corpus-mirror/rebuild-poi-batch-1.ps1";

    [Fact]
    public void The_rebuild_reads_the_three_fields_out_of_the_record()
    {
        string script = Read(Rebuild);

        script.ShouldContain(
            "Get-RecordField $entry 'title'",
            Case.Sensitive,
            $"{Rebuild} must take title from the record");
        script.ShouldContain(
            "Get-RecordField $entry 'notes'",
            Case.Sensitive,
            $"{Rebuild} must take notes from the record");
        script.ShouldContain(
            "Get-RecordField $document 'addedDate'",
            Case.Sensitive,
            $"{Rebuild} must take addedDate from the batch record");
    }

    [Fact]
    public void The_rebuild_can_compose_none_of_them()
    {
        string script = Read(Rebuild);

        // The title derivation. Absence alone would not be the rule — the assertion above is the
        // other half — but a script that reads the record AND still has this is one edit from
        // preferring it again.
        script.ShouldNotContain(
            "GetFileNameWithoutExtension",
            Case.Sensitive,
            $"{Rebuild} composes no title from a file name");

        // A parameter is an override, and an overridable addedDate is the whole finding: nothing
        // downstream can tell a restamped batch from an intaken one.
        Match parameters = Regex.Match(script, @"^param\((?<body>.*?)^\)", RegexOptions.Multiline | RegexOptions.Singleline);
        parameters.Success.ShouldBeTrue($"{Rebuild} has no param block, so this census read nothing");
        parameters.Groups["body"].Value.ShouldNotContain(
            "AddedDate",
            Case.Sensitive,
            $"{Rebuild} takes no parameter that could override the record's addedDate");

        // And no literal date anywhere: the ISO shape the script validates is written `\d{4}` in a
        // regex, so a run of four digits, a dash and the rest is a value rather than a pattern.
        Match literal = Regex.Match(script, @"[0-9]{4}-[0-9]{2}-[0-9]{2}");
        literal.Success.ShouldBeFalse(
            $"{Rebuild} carries the date literal '{literal.Value}'. The record states addedDate; a "
                + "second copy in the script is the one that will be stale.");
    }

    /// <summary>
    /// The record is read whole before the mirror is touched, so a gap in it stops a rebuild
    /// rather than interrupting one.
    /// </summary>
    /// <remarks>
    /// <c>corpus/</c> is git-ignored (FS-13 §1.1), so a rebuild that throws partway leaves a
    /// half-written tree nothing in git can show — and the throw also skips the closing
    /// <c>"N of M entries written"</c> line, so the run's own account of how far it got is the one
    /// output that never prints. Reading a field as its entry's turn came made that the normal
    /// failure: with the gap on the second of two entries, the first was written complete, and a
    /// field read during sidecar composition rather than before the copy left an entry directory
    /// holding a workbook and no <c>meta.yaml</c> at all.
    /// </remarks>
    [Fact]
    public void The_rebuild_reads_the_record_whole_before_it_touches_the_mirror()
    {
        string script = Read(Rebuild);

        // The first thing that reaches the disk.
        Match write = Regex.Match(script, @"New-Item|Copy-Item|Remove-Item|WriteAllBytes");
        write.Success.ShouldBeTrue($"{Rebuild} writes nothing, so this census read nothing");

        // Every read of the record goes through one of these two, so the last of them is the last
        // moment the rebuild can discover that the record is short.
        int lastRead = Math.Max(
            script.LastIndexOf("$entry", StringComparison.Ordinal),
            script.LastIndexOf("$document", StringComparison.Ordinal));
        lastRead.ShouldBeGreaterThan(-1, $"{Rebuild} names neither $document nor $entry");

        lastRead.ShouldBeLessThan(
            write.Index,
            $"{Rebuild} reads the record after it has begun writing. A record missing a field then "
                + "interrupts a rebuild instead of stopping one, and what is already on disk is "
                + "under a root git cannot show.");
    }

    /// <summary>A non-blank string property, or null when it is absent or blank.</summary>
    private static string? Text(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
                ? value.GetString()
                : null;

    private static string Read(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Absolute(string relativePath) =>
        Path.Combine(HarnessFixturePaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
