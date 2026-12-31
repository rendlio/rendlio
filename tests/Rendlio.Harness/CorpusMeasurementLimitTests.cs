using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The two things this corpus's measurement cannot say, held to the documents that say so.
/// </summary>
/// <remarks>
/// <para>Both are limits rather than results, and both live only in prose today. RUBRIC §8 has two
/// requirements and <c>tools/corpus-mirror/flagging-probe.ps1</c> measures one of them, because the
/// other needs a render in the <c>ofl-only</c> profile: <c>sheets convert</c> has no font-profile
/// selector (FS-10 §2) and that profile's faces are fetched into a git-ignored directory (ADR-014).
/// <c>convert</c> itself paginates and emits PDF and PNG today — the older reading here, that it
/// "has no layout stage and no output stage in this build", was RE-886's line and was corrected by
/// RE-1157. And <c>F-REC-missing-cache</c> is an M1 feature whose specified behaviour is to differ from
/// its own oracle, so the files carrying it score a standing CRITICAL for behaviour FS-11 asked
/// for — FS-13 <c>OPEN-19</c>.</para>
/// <para><strong>Why prose is not enough.</strong> A limit that is only written down goes stale
/// silently: the probe could grow a <c>convert</c> mode and leave three documents describing a
/// diagnose-only reading, or a later batch could admit a fifth file carrying the tag and leave
/// <c>OPEN-19</c> saying four. That second one is not hypothetical — the count these assertions pin
/// was itself a correction, from three to four, and the document it corrected had stated three since
/// the batch landed. Nothing in this repository reads either number: <c>harness validate</c> checks
/// an entry's id, hash, size class, locale, tags and permission reference, and no gate reads the
/// probe's report at all.</para>
/// <para>The behavioural half — running the probe and the rebuild and asserting on what they
/// write — needs a PowerShell harness, a built CLI and a staged corpus, and is tracked separately.
/// These are censuses over committed text and the corpus-intake records, which is what can be held
/// without any of that. The sibling suite <see cref="PoiBatchRecordTests"/> covers the batch record
/// itself.</para>
/// <para>The corpus-intake records and the batch summary are unpublished and this repository does not
/// carry them, so every census here that reads one is skipped; the probe-script census still runs.
/// </para>
/// </remarks>
public sealed class CorpusMeasurementLimitTests
{
    private const string Probe = "tools/corpus-mirror/flagging-probe.ps1";

    /// <summary>
    /// The subject of §8's unmeasured half: the <c>ofl-only</c> profile's substituted-font list.
    /// </summary>
    /// <remarks>
    /// Named rather than paraphrased because it is the thing that distinguishes the two halves. A
    /// probe that measured it would stop saying this, which is the signal these assertions carry.
    /// </remarks>
    private const string UnmeasuredSubject = "fonts.substitutions";

    /// <summary>
    /// The probe's report declares which half of RUBRIC §8 the numbers in it cover.
    /// </summary>
    /// <remarks>
    /// §8 asks two things: that every tag in O(f) appear in <c>features[]</c> with a non-rendered
    /// status and a count of at least one, and that in the <c>ofl-only</c> profile every substituted
    /// font also appear in <c>fonts.substitutions</c>. Only the first is observable through
    /// <c>diagnose</c>. So for as long as the probe's <c>mode</c> is <c>diagnose</c> its report has to
    /// say that in the artifact, where a reader of the numbers is, rather than only in a paragraph
    /// they would have to go and find. Teaching the probe <c>convert</c> changes <c>mode</c>, and the
    /// rule below lifts with it.
    /// </remarks>
    [Fact]
    public void The_probe_report_declares_which_half_of_rubric_8_it_measured()
    {
        Dictionary<string, string> document = ProbeDocument();

        // Positive control: the block is parsed out of the script, so a rename would otherwise
        // leave every assertion below reading an empty dictionary.
        document.Keys.ShouldContain("schemaVersion", $"{Probe} writes no schemaVersion");
        document.Keys.ShouldContain("rows", $"{Probe} writes no rows");

        document["mode"].ShouldBe(
            "'diagnose'",
            $"{Probe}'s mode changed. If it now runs convert, RUBRIC §8's second half became "
                + "measurable — re-run it, and move the three documents that call this reading "
                + "diagnose-only.");

        document.Keys.ShouldContain(
            "measured",
            $"{Probe} states no `measured`, so its report does not say what its numbers cover");
        document.Keys.ShouldContain(
            "notMeasured",
            $"{Probe} runs diagnose and states no `notMeasured`. §8's {UnmeasuredSubject} half is "
                + "not a half that came out clean; it is a half nobody has looked at, and a report "
                + "that does not say so reads as §8 having been checked.");

        document["notMeasured"].ShouldContain(
            UnmeasuredSubject,
            Case.Sensitive,
            $"{Probe}'s notMeasured does not name {UnmeasuredSubject}, which is the half a "
                + "diagnose-only run cannot see");
    }

    /// <summary>The <c>$document</c> the probe writes its report from, as key to unparsed value.</summary>
    /// <returns>The ordered hashtable's entries, in the order the script lists them.</returns>
    /// <remarks>
    /// Read out of the script's text rather than by running it: this project references nothing and
    /// a run needs a built CLI and a staged corpus. Anchored on <c>$document</c> because the script
    /// builds several other <c>[ordered]@{}</c> literals for the per-tag verdicts.
    /// </remarks>
    private static Dictionary<string, string> ProbeDocument()
    {
        Match block = Regex.Match(
            Read(Probe),
            @"^\$document = \[ordered\]@\{\n(?<body>.*?)^\}",
            RegexOptions.Multiline | RegexOptions.Singleline);

        block.Success.ShouldBeTrue($"{Probe} builds no $document, so this census read nothing");

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in block.Groups["body"].Value.Split('\n'))
        {
            Match field = Regex.Match(line, @"^\s+(?<key>[A-Za-z][A-Za-z0-9]*)\s+=\s+(?<value>.+?)\s*$");
            if (field.Success)
            {
                fields[field.Groups["key"].Value] = field.Groups["value"].Value;
            }
        }

        return fields;
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// A repo-relative path, or — for a bare file name — an unpublished corpus-intake record.
    /// </summary>
    private static string Absolute(string relativePath) =>
        relativePath.Contains('/', StringComparison.Ordinal)
            ? Path.Combine(HarnessFixturePaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar))
            : HarnessFixturePaths.CorpusIntakeRecord(relativePath);
}
