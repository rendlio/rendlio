namespace Rendlio.Licensing.Tests;

/// <summary>
/// Holds FS-15 §4's filename-scoping rule to the probe list it scopes, to FS-10 §5's copy of that
/// list, and to the §2/§5 acceptance rule its last sentence asserts.
/// </summary>
/// <remarks>
/// <para>
/// Same shape as <see cref="Fs15ClaimContractTests"/> and <c>Fs12RatioContractTests</c> — assert
/// that a module's restatements of one fact still agree, so an edit to one alone fails a gate
/// instead of leaving a normative document quietly contradicting itself. The claim contract next
/// door guards the payload; this one guards the file the payload arrives in.
/// </para>
/// <para>
/// What makes the filename worth a gate of its own is that it is not revisable after shipping.
/// §4's probe list is compiled into every release binary, and `~/.rendlio/` is one directory
/// shared by whatever Rendlio products a machine has installed — so a second engine that reused
/// `Rendlio.Sheets.license` would shadow or clobber the flagship licence on any host with both, and no
/// v1 build in the field could be taught otherwise. The rule that stops it is one sentence of
/// prose in a Markdown file: nothing else in this tree can check it, because
/// <c>Rendlio.Licensing</c> is a scaffold with no discovery code yet (that arrives with RE-10's
/// rider children) and <c>spec/fixtures/LIC/</c> does not exist. For the whole interval between
/// this document and that implementation the naming convention is held together by review alone.
/// </para>
/// <para>
/// The suite-bundle filename is deliberately undecided, and that asymmetry is the second thing
/// under guard. §4 defers it with a trigger — before the first suite SKU is sold — and §17's
/// OPEN-6 row is where CONTRIBUTING.md requires that deferral to be tracked; a §4 that invented a
/// cross-engine filename instead would be freezing a guess into shipped binaries, which is the
/// precise failure the deferral exists to avoid. What makes deferring safe is FS-15's
/// accept-own-product-id-or-<c>suite</c> rule: a suite licence saved under an engine's own
/// filename verifies today, so no customer waits on OPEN-6. Narrow that rule back and §4's
/// closing sentence becomes false — which is why this class checks §2 and §5 too, even though
/// <see cref="Fs15ClaimContractTests"/> guards them for their own sake.
/// </para>
/// </remarks>
public sealed class Fs15FilenameContractTests
{
    private const string Fs15 = "docs/FS/FS-15-licensing.md";
    private const string Fs10 = "docs/FS/FS-10-cli.md";

    private const string FormatHeading = "## 1. Licence file format";
    private const string DiscoveryHeading = "## 4. Discovery order";
    private const string ClaimsHeading = "## 2. Payload claims";
    private const string VerifyHeading = "## 5. Verification algorithm";
    private const string OpenHeading = "## 17. Open decisions";
    private const string CliDiscoveryHeading = "## 5. Licence resolution (with FS-15)";

    /// <summary>The one licence filename that exists — the bare name belongs to this engine forever.</summary>
    private const string FlagshipFilename = "Rendlio.Sheets.license";

    /// <summary>
    /// The four facts §4's scoping paragraph has to keep stating. Each is a separable decision:
    /// that filenames are scoped at all, which audience the flagship name belongs to, that the
    /// name is never reused by a sibling engine, and when the undecided suite filename is due.
    /// </summary>
    private static readonly string[] ScopingFacts =
    [
        "product-scoped",
        "`Rendlio.Sheets.license` is the `aud: \"sheets\"` filename",
        "never reusing `Rendlio.Sheets.license`",
        "before the first suite SKU is sold",
    ];

    [Fact]
    public void Section_4_scopes_the_licence_filename_to_a_product()
    {
        // The paragraph is the whole rule. There is no code, no fixture and no schema behind it
        // yet, so a phrase dropped here is a convention silently withdrawn.
        string discovery = Section(Doc(Fs15), DiscoveryHeading);

        string[] missing =
        [
            .. ScopingFacts.Where(fact => !discovery.Contains(fact, StringComparison.Ordinal)),
        ];

        Assert.True(
            missing.Length == 0,
            "FS-15 §4 no longer states that licence filenames are product-scoped. Missing: "
            + $"{string.Join(" || ", missing)}.");
    }

    [Fact]
    public void The_scoped_name_is_the_name_the_probe_list_actually_looks_for()
    {
        // Scoping a filename the probes do not use would be decoration. Items 3 and 4 are the two
        // places a name is read off disk, and item 4 is the shared-directory one that makes the
        // rule load-bearing rather than tidy.
        string discovery = Section(Doc(Fs15), DiscoveryHeading);

        Assert.True(
            discovery.Contains($"3. File `{FlagshipFilename}` in the current working directory.", StringComparison.Ordinal),
            $"FS-15 §4 item 3 no longer probes `{FlagshipFilename}` in the working directory, so "
            + "§4's scoping paragraph names a filename this engine does not look for.");

        Assert.True(
            discovery.Contains($"4. File `~/.rendlio/{FlagshipFilename}`", StringComparison.Ordinal),
            $"FS-15 §4 item 4 no longer probes `~/.rendlio/{FlagshipFilename}`. That probe is the "
            + "reason the filename has to be product-scoped: the directory is shared by every "
            + "co-installed Rendlio engine, so a reused name shadows the flagship licence.");
    }

    [Fact]
    public void Neither_discovery_section_names_a_licence_filename_that_has_not_been_decided()
    {
        // The hard rule behind the deferral: no invented suite filename, no invented cross-engine
        // probe. Both lists ship inside v1 binaries, so a name added here is a name that cannot be
        // taken back — and the sweep covers FS-10 §5 as well because that copy is the normative
        // CLI contract, and a name smuggled into one list alone is drift either way.
        (string Module, string Heading)[] lists =
        [
            (Fs15, DiscoveryHeading),
            (Fs10, CliDiscoveryHeading),
        ];

        foreach ((string module, string heading) in lists)
        {
            string[] invented =
            [
                .. LicenceFilenames(Section(Doc(module), heading))
                    .Where(name => name != FlagshipFilename)
                    .Distinct(StringComparer.Ordinal),
            ];

            Assert.True(
                invented.Length == 0,
                $"{module}'s discovery list names licence filenames other than "
                + $"`{FlagshipFilename}` ({string.Join(", ", invented)}). The suite-bundle "
                + "filename and its cross-engine probe are undecided (§17 OPEN-6) precisely "
                + "because the probe list freezes inside shipped v1 binaries — a guess here "
                + "cannot be withdrawn from builds already in the field.");
        }
    }

    [Fact]
    public void The_two_discovery_lists_still_agree_on_the_probed_paths()
    {
        // §4 says it is "identical to FS-10 §5, which is the normative CLI contract". The scoping
        // paragraph lives in §4 only, so the halves can now drift: a probe changed on the CLI side
        // would leave the rule scoping a name the shipped binary no longer reads.
        string cli = Section(Doc(Fs10), CliDiscoveryHeading);

        Assert.True(
            cli.Contains($"`./{FlagshipFilename}`", StringComparison.Ordinal)
            && cli.Contains($"`~/.rendlio/{FlagshipFilename}`", StringComparison.Ordinal),
            $"FS-10 §5 no longer probes both `./{FlagshipFilename}` and "
            + $"`~/.rendlio/{FlagshipFilename}`, so FS-15 §4's claim to be identical to it is "
            + $"false: {cli}");

        Assert.True(
            Section(Doc(Fs15), DiscoveryHeading).Contains("identical to FS-10 §5", StringComparison.Ordinal),
            "FS-15 §4 no longer defers to FS-10 §5 as the normative CLI contract, so nothing says "
            + "which of the two lists wins when they disagree.");
    }

    [Fact]
    public void The_rule_follows_the_probe_list_instead_of_joining_it()
    {
        // Placement is not cosmetic. The paragraph is prose about the list, not a sixth source to
        // resolve, and §5 step 9 dispatches on the item numbers ("steps 4.1-4.2" are the explicit
        // sources, "4.3-4.4" the discovered ones) — so a rule that landed inside the list would
        // renumber the boundary deciding whether a broken licence hard-fails a build or is ignored.
        string discovery = Section(Doc(Fs15), DiscoveryHeading);

        int lastItem = discovery.IndexOf("5. Nothing found", StringComparison.Ordinal);
        Assert.True(lastItem >= 0, "FS-15 §4's probe list no longer ends at item 5.");

        // Placement of whatever facts are present, deliberately: a fact that has gone missing
        // altogether is the other test's finding, and reporting it twice would send whoever broke
        // the gate looking for a paragraph that moved when it was only reworded.
        string[] misplaced =
        [
            .. ScopingFacts
                .Select(fact => (Fact: fact, At: discovery.IndexOf(fact, StringComparison.Ordinal)))
                .Where(found => found.At >= 0 && found.At < lastItem)
                .Select(found => found.Fact),
        ];

        Assert.True(
            misplaced.Length == 0,
            "FS-15 §4 states its scoping rule inside the probe list rather than after it. It is "
            + $"prose about the list, not a source in it ({string.Join(" || ", misplaced)}).");

        string[] extraItems =
        [
            .. discovery
                .Split('\n')
                .Where(line => line.StartsWith("6. ", StringComparison.Ordinal)),
        ];

        Assert.True(
            extraItems.Length == 0,
            "FS-15 §4's probe list has grown past its fifth item, which must stay the "
            + "nothing-found terminal case: "
            + $"{string.Join(" || ", extraItems)}");
    }

    [Fact]
    public void The_deferred_suite_filename_is_registered_as_an_open_decision()
    {
        // CONTRIBUTING.md's rule for anything the spec declines to decide: an OPEN-n row carrying a
        // discovery task, not a silent gap. §4 and the row must also defer on the same trigger —
        // a register entry due later than the sentence promises is a deferral nobody honours.
        string doc = Doc(Fs15);
        string row = Row(Section(doc, OpenHeading), "| OPEN-6 |");

        Assert.True(
            row.Contains("Suite-bundle licence filename", StringComparison.Ordinal)
            && row.Contains("cross-engine discovery rule", StringComparison.Ordinal),
            $"FS-15 §17's OPEN-6 row no longer tracks the two things §4 defers: {row}");

        Assert.True(
            row.Contains("before the first suite SKU is sold", StringComparison.Ordinal),
            "FS-15 §17's OPEN-6 row no longer carries the deadline §4 states, so the register and "
            + $"the rule disagree about when the decision is due: {row}");
    }

    [Fact]
    public void Section_1_points_at_the_scoping_rule_rather_than_restating_it()
    {
        // §1 is where a reader meets the filename, several sections before the rule that scopes it.
        // A pointer keeps one normative home for the rule; a second copy of the rule would be a
        // second thing to keep in step.
        string format = Section(Doc(Fs15), FormatHeading);

        Assert.True(
            format.Contains($"Recommended filename: `{FlagshipFilename}` (product-scoped — §4)", StringComparison.Ordinal),
            "FS-15 §1 no longer points from the recommended filename to §4's scoping rule, so a "
            + $"reader can take `{FlagshipFilename}` for a name any Rendlio engine may use: {format}");
    }

    [Fact]
    public void The_verifies_normally_promise_is_what_sections_2_and_5_actually_say()
    {
        // §4's closing sentence is the reason OPEN-6 can wait: a suite licence saved under an
        // engine's own filename verifies today, so nobody is blocked on the undecided name. That
        // is a claim about a rule stated elsewhere in this document. Fs15ClaimContractTests guards
        // §2's `aud` row and §5 step 7 for their own sake; this asserts the sentence in §4 still
        // has them behind it, so narrowing `aud` back to "exactly `sheets`" fails a gate that
        // names the paragraph it falsifies rather than only the row it edits.
        string doc = Doc(Fs15);

        Assert.True(
            Section(doc, DiscoveryHeading)
                .Contains("a verifier accepts its own product id or `suite`", StringComparison.Ordinal),
            "FS-15 §4 no longer states why a suite licence verifies under an engine's own "
            + "filename, so the deferral in the sentence before it has no stated interim answer.");

        Assert.True(
            Row(Section(doc, ClaimsHeading), "| `aud` |")
                .Contains("its own product id **or** `suite`", StringComparison.Ordinal),
            "FS-15 §2's `aud` row no longer accepts `suite`, so §4's promise that a suite licence "
            + "saved under an engine's own filename verifies normally is false and the module "
            + "contradicts itself.");

        Assert.True(
            Line(Section(doc, VerifyHeading), "7. ")
                .Contains("accept-own-product-id-or-`suite`", StringComparison.Ordinal),
            "FS-15 §5 step 7 no longer applies the accept-own-product-id-or-`suite` check, so the "
            + "verifier §4 points a suite licensee at would reject them.");
    }

    /// <summary>
    /// Every <c>*.license</c> filename a section names, in document order and with duplicates —
    /// matched by walking back from the extension over filename characters, so a path prefix
    /// (<c>~/.rendlio/</c>) or a code fence stops the token but a compound name
    /// (<c>Rendlio.Suite.license</c>) does not. Case-sensitive, which is why the
    /// <c>RENDLIO_LICENSE</c> environment variable in item 2 is not a match.
    /// </summary>
    /// <param name="section">The section text.</param>
    /// <returns>The filenames, extension included.</returns>
    private static string[] LicenceFilenames(string section)
    {
        const string Extension = ".license";

        List<string> names = [];
        for (int at = section.IndexOf(Extension, StringComparison.Ordinal);
             at >= 0;
             at = section.IndexOf(Extension, at + Extension.Length, StringComparison.Ordinal))
        {
            int start = at;
            while (start > 0 && (char.IsLetterOrDigit(section[start - 1]) || section[start - 1] is '.' or '-' or '_'))
            {
                start--;
            }

            names.Add(section[start..(at + Extension.Length)]);
        }

        return [.. names];
    }

    /// <summary>The single table row of <paramref name="section"/> containing <paramref name="needle"/>.</summary>
    /// <param name="section">The section text.</param>
    /// <param name="needle">Text unique to the wanted row.</param>
    /// <returns>The row's line.</returns>
    private static string Row(string section, string needle) =>
        Only(
            [
                .. section
                    .Split('\n')
                    .Where(line => line.StartsWith('|') && line.Contains(needle, StringComparison.Ordinal)),
            ],
            $"a table row containing '{needle}'");

    /// <summary>The single line of <paramref name="section"/> starting with <paramref name="prefix"/>.</summary>
    /// <param name="section">The section text.</param>
    /// <param name="prefix">The line's leading text, ignoring indentation.</param>
    /// <returns>The trimmed line.</returns>
    private static string Line(string section, string prefix) =>
        Only(
            [
                .. section
                    .Split('\n')
                    .Select(line => line.Trim())
                    .Where(line => line.StartsWith(prefix, StringComparison.Ordinal)),
            ],
            $"a line starting '{prefix}'");

    /// <summary>
    /// The one match, failing by name when there is none or more than one — <c>Single</c> would
    /// report "Sequence contains no matching element", which tells whoever broke the gate nothing
    /// about which row or line went missing.
    /// </summary>
    /// <param name="matches">The candidate lines.</param>
    /// <param name="sought">What was being looked for, for the failure message.</param>
    /// <returns>The single match.</returns>
    private static string Only(string[] matches, string sought)
    {
        Assert.True(
            matches.Length == 1,
            matches.Length == 0
                ? $"FS-15 no longer has {sought}."
                : $"FS-15 has {matches.Length} of {sought}, so the gate cannot tell which is "
                    + $"normative ({string.Join(" || ", matches)}).");

        return matches[0];
    }

    /// <summary>The text of one <c>##</c> section, up to the next one.</summary>
    /// <param name="markdown">The full document.</param>
    /// <param name="heading">The section's exact heading line.</param>
    /// <returns>The section text, heading included.</returns>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"No section '{heading}'.");

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    /// <summary>The text of a repo-relative document.</summary>
    /// <param name="relative">The path, forward-slashed.</param>
    /// <returns>The document's text.</returns>
    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));
}
