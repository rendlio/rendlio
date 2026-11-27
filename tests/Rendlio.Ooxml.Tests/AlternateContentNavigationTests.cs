using System.Text;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The other half of the §2.3 filter's contract: that a reader which navigates by subtree —
/// <see cref="XmlReader.Skip"/> and <see cref="XmlReader.ReadSubtree"/> rather than a flat
/// <see cref="XmlReader.Read"/> loop — sees exactly what it would have seen inline.
/// </summary>
/// <remarks>
/// Separate from <c>AlternateContentTests</c> because it tests a different claim. Those tests
/// assert which branch wins; these assert that the splice is invisible to the navigation
/// primitives, which the filter does not override and which are therefore built entirely out of
/// its <see cref="XmlReader.Read"/> and <see cref="XmlReader.Depth"/>. FS-01 §3 specifies the
/// worksheet parse as a single forward pass over a long list of elements, most of which are
/// ignored — so skipping a subtree is the normal case for every part reader that will wrap this
/// filter, not an exotic one.
/// </remarks>
public sealed class AlternateContentNavigationTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Unknown = "http://example.invalid/not-understood";

    [Fact]
    public void Skipping_an_element_that_contains_an_alternate_content_lands_on_the_next_sibling()
    {
        // The case a §3 reader hits constantly: an element it does not care about, which happens
        // to contain markup-compatibility wrapping. Skip must consume the whole thing — wrapper,
        // branch and all — and leave the reader on what follows.
        string xml = Document(
            """<ignored><mc:AlternateContent><mc:Choice Requires="un"><a>no</a></mc:Choice><mc:Fallback><b>yes</b></mc:Fallback></mc:AlternateContent></ignored><after>tail</after>""");

        Walk walk = Navigate(xml, skip: "ignored");

        walk.Elements.ShouldBe(["root@0", "after@1"]);
        walk.Text.ShouldBe("tail");
        walk.Skips.ShouldBe(0);
    }

    [Fact]
    public void Skipping_an_element_inside_a_spliced_branch_stays_inside_the_branch()
    {
        // Skip() is written in terms of Depth, and inside a branch the filter is subtracting two
        // levels from it. If the correction were wrong by even one, the skip would either stop
        // early — leaving the reader mid-subtree — or run past the branch and swallow its sibling.
        string xml = Document(
            """<mc:AlternateContent><mc:Fallback><ignored><deep/></ignored><kept>yes</kept></mc:Fallback></mc:AlternateContent><after>tail</after>""");

        Walk walk = Navigate(xml, skip: "ignored");

        walk.Elements.ShouldBe(["root@0", "kept@1", "after@1"]);
        walk.Text.ShouldBe("yestail");
    }

    [Fact]
    public void Skipping_the_last_element_of_a_branch_lands_past_the_wrapper()
    {
        // The boundary itself: the skipped element's end tag is the branch's last child, so
        // finishing the skip and unwinding the splice happen at the same point.
        string xml = Document(
            """<mc:AlternateContent><mc:Fallback><ignored><deep/></ignored></mc:Fallback></mc:AlternateContent><after>tail</after>""");

        Walk walk = Navigate(xml, skip: "ignored");

        walk.Elements.ShouldBe(["root@0", "after@1"]);
        walk.Text.ShouldBe("tail");
    }

    [Fact]
    public void Skipping_matches_what_the_same_document_written_inline_gives()
    {
        // The filter's whole promise, stated as an equivalence rather than as a list of nodes:
        // resolving the wrapper away must give a reader the same walk as a producer who had
        // written the winning branch's content directly.
        Walk wrapped = Navigate(
            Document(
                """<before/><mc:AlternateContent><mc:Choice Requires="un"><no/></mc:Choice><mc:Fallback><ignored><deep/></ignored><kept>yes</kept></mc:Fallback></mc:AlternateContent><after>tail</after>"""),
            skip: "ignored");

        Walk inline = Navigate(
            Document("""<before/><ignored><deep/></ignored><kept>yes</kept><after>tail</after>"""),
            skip: "ignored");

        wrapped.Elements.ShouldBe(inline.Elements);
        wrapped.Text.ShouldBe(inline.Text);
    }

    [Fact]
    public void A_subtree_reader_over_a_branch_sees_the_branch_content()
    {
        // ReadSubtree is the other primitive a part reader reaches for — FS-01 §3 hands whole
        // elements to other modules (cols, mergeCells, conditionalFormatting), and a subtree
        // reader is how that is done without letting the callee run off the end of the element.
        string xml = Document(
            """<holder><mc:AlternateContent><mc:Choice Requires="un"><no/></mc:Choice><mc:Fallback><kept>yes</kept></mc:Fallback></mc:AlternateContent></holder><after>tail</after>""");

        var names = new List<string>();
        var text = new StringBuilder();
        string? tail = null;

        Run(xml, reader =>
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (string.Equals(reader.LocalName, "holder", StringComparison.Ordinal))
                {
                    using XmlReader subtree = reader.ReadSubtree();
                    while (subtree.Read())
                    {
                        if (subtree.NodeType == XmlNodeType.Element)
                        {
                            names.Add(subtree.LocalName);
                        }
                        else if (subtree.NodeType == XmlNodeType.Text)
                        {
                            text.Append(subtree.Value);
                        }
                    }
                }
                else if (string.Equals(reader.LocalName, "after", StringComparison.Ordinal))
                {
                    tail = reader.ReadElementContentAsString();
                }
            }
        });

        // The subtree saw the resolved branch and nothing of the wrapper, and the outer reader
        // resumed correctly afterwards.
        names.ShouldBe(["holder", "kept"]);
        text.ToString().ShouldBe("yes");
        tail.ShouldBe("tail");
    }

    [Fact]
    public void Skipping_an_element_whose_alternate_content_is_dropped_still_warns()
    {
        // A skip must not swallow the report entry: the element inside was discarded, and
        // FS-00 §3 wants that recorded whether or not the reader looked at it.
        string xml = Document(
            """<ignored><mc:AlternateContent><mc:Choice Requires="un"><a>dropped</a></mc:Choice></mc:AlternateContent></ignored>""");

        Walk walk = Navigate(xml, skip: "ignored");

        walk.Elements.ShouldBe(["root@0"]);
        walk.Skips.ShouldBe(1);
    }

    /// <summary>What one navigating pass saw.</summary>
    private sealed record Walk(
        IReadOnlyList<string> Elements,
        string Text,
        IReadOnlyList<ReportWarning> Warnings,
        IReadOnlyList<FeatureEntry> Features)
    {
        /// <summary>
        /// How many <c>mc:AlternateContent</c> elements this pass dropped, read off the
        /// <c>F-PARSE-mc-compat</c> occurrence. It was W1029's count until RE-1148 retired the
        /// warning; the occurrence carried the same number all along and is now the only record,
        /// which is the whole of what §2.3 changed.
        /// </summary>
        internal int Skips => Features
            .Where(static entry => string.Equals(
                entry.Id,
                Rendlio.Report.Features.F_PARSE_McCompat,
                StringComparison.Ordinal))
            .Sum(static entry => entry.Count);
    }

    private static string Document(string body) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}" xmlns:un="{Unknown}">{body}</root>""";

    /// <summary>
    /// Walks a document the way a §3 part reader does: forward, one element at a time, calling
    /// <see cref="XmlReader.Skip"/> on the elements it does not want.
    /// </summary>
    private static Walk Navigate(string xml, string skip)
    {
        var elements = new List<string>();
        var text = new StringBuilder();

        (IReadOnlyList<ReportWarning> warnings, IReadOnlyList<FeatureEntry> features) = Run(xml, reader =>
        {
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element
                    && string.Equals(reader.LocalName, skip, StringComparison.Ordinal))
                {
                    // Skip leaves the reader on the node after the element's end tag, so the
                    // loop must not also Read.
                    reader.Skip();
                    continue;
                }

                if (reader.NodeType == XmlNodeType.Element)
                {
                    elements.Add(reader.LocalName + "@" + reader.Depth.ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                }
                else if (reader.NodeType == XmlNodeType.Text)
                {
                    text.Append(reader.Value);
                }

                reader.Read();
            }
        });

        return new Walk(elements, text.ToString(), warnings, features);
    }

    private static (IReadOnlyList<ReportWarning> Warnings, IReadOnlyList<FeatureEntry> Features) Run(
        string xml,
        Action<XmlReader> body)
    {
        var report = new ReportBuilder(ParseWarnings.Messages);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using XmlReader filtered = AlternateContent.CreateReader(guarded, report, "part.xml");

        body(filtered);

        CompatibilityReport sealed_ = GraphRun.Seal(report);
        return (sealed_.Warnings, sealed_.Features);
    }
}
