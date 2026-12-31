using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Streams <c>xl/sharedStrings.xml</c> into the workbook's string table: one pass, each <c>si</c>
/// appended to an array in document order (FS-01 §3, §5).
/// </summary>
/// <remarks>
/// <para>Three of §3's sentences about this part are load-bearing and each shows up as code here.
/// <b>One pass</b> — the reader is forward-only and nothing is revisited. <b>The attributes are
/// ignored</b> — <c>sst/@count</c> and <c>sst/@uniqueCount</c> are never read, so a file that
/// under- or over-declares its own size cannot make Rendlio allocate to its claim or stop early;
/// the actual count is whatever the pass found. <b>References are shared</b> — the array holds the
/// <see cref="RichText"/> objects themselves, so every cell with the same <c>t="s"</c> index shares
/// one instance rather than a copy, which is what keeps a million-cell sheet of repeated labels
/// inside §3's memory budget.</para>
/// <para>The entry count is capped by FS-12 §5's <see cref="ResourceLimits.MaxSharedStrings"/>
/// (W8101, exit 4) and the pass takes a governor checkpoint every
/// <see cref="ResourceGovernor.EntryCheckpointInterval"/> entries — FS-12 §6 item 3's cadence,
/// kept by <see cref="CheckpointCounter"/> rather than by an inlined counter.</para>
/// <para>What this reader does <em>not</em> do is put strings into cells. §4.3's value reader
/// consumes the table for <c>t="s"</c> (and raises W1017 for an index that does not address it) and
/// calls <see cref="RichTextReader"/> directly for <c>t="inlineStr"</c>.</para>
/// </remarks>
public static class SharedStringReader
{
    private const string StringItemElement = "si";

    /// <summary>
    /// Reads the workbook's shared-string table.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">
    /// The run's governor; its <see cref="ResourceLimits.MaxSharedStrings"/> is enforced here.
    /// </param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="strings">
    /// The workbook's rich-text reader. Passed in rather than created here because the worksheet
    /// value reader shares it — W2009's "once per workbook" is a fact about the run.
    /// </param>
    /// <returns>
    /// The table, indexed by <c>t="s"</c>, or an empty list when the workbook points at no
    /// shared-string part.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part is malformed: W1004, <c>invalid-input</c>, exit 3. FS-01 §2.1 makes the table
    /// required-when-referenced, and the workbook's own relationship to it <em>is</em> the
    /// reference — §3 reads the part before any sheet, so there is no later moment at which
    /// "referenced" could still be in doubt.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// The part <em>holds</em> more entries than <see cref="ResourceLimits.MaxSharedStrings"/>
    /// allows (FS-12 §5, W8101): <c>resource-limit</c>, exit 4. Holds, not declares — the pass
    /// counts <c>si</c> elements and never reads <c>sst/@count</c>, so a file cannot talk its way
    /// past the cap or into it.
    /// </exception>
    public static IReadOnlyList<RichText> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        RichTextReader strings)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(strings);

        if (FindSharedStrings(graph) is not OpcPart part)
        {
            return [];
        }

        int max = governor.Limits.MaxSharedStrings;
        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        List<RichText> table = PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.RequiredWhenReferenced,
                reader =>
                {
                    PartRoot.Require(reader, part.Name, PartRoot.SharedStrings);
                    return ParseTable(reader, strings, checkpoints, max);
                })

            // Unreachable: PartReader returns null only for an *optional* part it skipped (§1.4),
            // and a required-when-referenced part that is being read is not one.
            ?? throw new InvalidOperationException("The shared-string part yielded no table.");

        // §2.1's "shared strings incl. rich runs and _xHHHH_ escapes", read faithfully. Recorded
        // even though nothing deviated: FS-09 §3 keeps `rendered` entries out of a convert-mode
        // report and shows them in diagnose. objectId carries the part name for the reason FS-01
        // OPEN-12 sets out.
        report.Add(
            Features.F_PARSE_SharedStrings,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, part.Name));

        return table;
    }

    /// <summary>
    /// The shared-string part the <em>workbook</em> points at. The relationship's source decides
    /// rather than the role alone, the same rule <see cref="ThemeReader"/> applies.
    /// </summary>
    private static OpcPart? FindSharedStrings(OpcPartGraph graph)
    {
        if (graph.Workbook?.Part is not OpcPart workbook)
        {
            return null;
        }

        return graph.OfRole(PartRole.SharedStrings)
            .FirstOrDefault(table => string.Equals(table.Source, workbook.Name, StringComparison.Ordinal))
            ?.Part;
    }

    /// <summary>
    /// One forward pass. <c>si</c> is matched on local name and namespace at any depth, the way the
    /// other flat readers in this project do — the schema puts it in exactly one place, and
    /// <see cref="RichTextReader.Read"/> consumes each one whole, so a <c>si</c> nested inside
    /// another is skipped by that walk rather than counted twice here.
    /// </summary>
    private static List<RichText> ParseTable(
        XmlReader reader,
        RichTextReader strings,
        CheckpointCounter checkpoints,
        int max)
    {
        var entries = new List<RichText>();

        // The entry being read is at index entries.Count until it is appended, so the path needs no
        // counter of its own and cannot drift from the list. Hoisted out of the loop: one delegate
        // for the whole part, and RichTextReader calls it only when it has something to report.
        ReportLocation Locate() => ReportLocation.ForObject(null, EntryPath(entries.Count));
        Func<ReportLocation> locate = Locate;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal)
                || !string.Equals(reader.LocalName, StringItemElement, StringComparison.Ordinal))
            {
                continue;
            }

            // Checked before the entry is read, so the one past the cap is never materialised —
            // the point of a cap on a hostile file is that it is not paid first. W8101's message
            // quotes the cap and not the count, which is why nothing counts past it either.
            if (entries.Count >= max)
            {
                throw new ResourceLimitException(LimitKind.SharedStrings, max);
            }

            entries.Add(strings.Read(reader, locate));
            checkpoints.Advance();
        }

        return entries;
    }

    // 1-based, the way an XPath predicate reads, so the report names "the fourth si" rather than an
    // off-by-one the operator has to decode — the spelling WorkbookReader uses for sheets/sheet[n].
    private static string EntryPath(int index) =>
        string.Format(CultureInfo.InvariantCulture, "sst/si[{0}]", index + 1);
}
