namespace Rendlio.Licensing.Tests;

/// <summary>
/// Holds FS-15's four copies of the payload claim set to each other: the §2 table (normative),
/// the §2 example payload, §5 step 7's validation list, and §16's COM-10 traceability line.
/// </summary>
/// <remarks>
/// <para>
/// Same shape as <c>Fs12RatioContractTests</c> and <c>AdrNumberingTests</c> — assert that a
/// module's own restatements of one fact still agree, so an edit to one alone fails a gate
/// instead of leaving a normative document quietly contradicting itself.
/// </para>
/// <para>
/// This module needs it more than most, because nothing else in the tree can check §2 in full.
/// RE-638 landed §5 steps 1–6 and the <c>spec/fixtures/LIC/</c> vectors, so the §2 <em>example</em>
/// now has one reader: <c>LicenseVectorIdentityTests</c> holds the happy-path vector's claims to it.
/// The §2 <em>table</em> still has none — the code that will enforce §5 step 7 arrives with RE-10's
/// later rider children, so until then the claim set is held together by review alone, and by this.
/// A claim that the table requires but the example omits is a claim
/// every future minting path copies wrongly; a claim the table requires but step 7 never
/// validates is a claim the verifier will not enforce.
/// </para>
/// <para>
/// The claim under guard is <c>aud</c>, and its hazard runs in two directions at once. §2 defines
/// <c>aud</c> as the *product audience* — the id of the product a licence unlocks, either this
/// engine's own (<c>sheets</c>) or the cross-engine <c>suite</c> — so one regression to catch is
/// <c>aud</c> narrowing back to "MUST be exactly <c>sheets</c>", which rejects every suite
/// licence the minting service will ever issue. The other is a <c>product</c> claim re-growing
/// beside it: the minting service composes <c>aud</c> and writes no <c>product</c> member at all,
/// so a verifier that required one would reject every real licence. §2's closing "Unknown extra
/// claims are ignored (forward compatibility)" is what makes the second safe to state — a stray
/// <c>product</c> member is ignored rather than consulted — and it is also why the discriminator
/// has to be right before the first licence is minted: a licence already in a customer's hands
/// cannot be re-scoped without a breaking licence-format v2.
/// </para>
/// </remarks>
public sealed class Fs15ClaimContractTests
{
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    private const string ClaimsHeading = "## 2. Payload claims";
    private const string VerifyHeading = "## 5. Verification algorithm";
    private const string CommunityHeading = "### 8.2 Embedded generic community licence";
    private const string InfoHeading = "## 10. `rendlio sheets license info`";
    private const string FixturesHeading = "## 15. Fixtures";
    private const string TraceabilityHeading = "## 16. Traceability";

    /// <summary>
    /// The spellings a superseded <c>product</c> claim would leave behind: its §2 table row, its
    /// member in the §2 example payload, its §5 step 7 failure reason, and its §15 fixture names.
    /// Each is claim syntax, so none of them matches the legitimate prose senses of the word —
    /// "product audience", "product id", or §10's <c>Product:</c> display line.
    /// </summary>
    private static readonly string[] SupersededProductClaimSpellings =
        ["| `product` |", "\"product\":", "bad-claims:product", "LIC/product-"];

    [Fact]
    public void Every_required_claim_is_present_in_the_section_2_example_payload()
    {
        // The example is what a reader — and the licence service that mints against this spec —
        // copies. A required claim missing from it is the defect that produces unscoped licences.
        string doc = Doc(Fs15);
        string payload = JsonBlock(Section(doc, ClaimsHeading));

        string[] missing =
        [
            .. RequiredClaims(doc)
                .Where(claim => !payload.Contains($"\"{claim}\":", StringComparison.Ordinal)),
        ];

        Assert.True(
            missing.Length == 0,
            "FS-15 §2's table requires these claims but its example payload does not carry them, "
            + "so the example mints a licence the table calls invalid "
            + $"({string.Join(", ", missing)}).");
    }

    [Fact]
    public void Every_required_claim_is_validated_by_section_5_step_7()
    {
        // §5 step 7 is the verifier's checklist. A claim the table marks required but step 7 never
        // names is required on paper only — the implementation has nothing telling it to enforce.
        string doc = Doc(Fs15);
        string step = Step(Section(doc, VerifyHeading), 7);

        string[] unvalidated =
        [
            .. RequiredClaims(doc)
                .Where(claim => !step.Contains($"`{claim}`", StringComparison.Ordinal)),
        ];

        Assert.True(
            unvalidated.Length == 0,
            "FS-15 §2's table requires these claims but §5 step 7 does not validate them, so a "
            + "payload omitting them would verify "
            + $"({string.Join(", ", unvalidated)}).");
    }

    [Fact]
    public void The_aud_row_states_both_allowed_values_and_the_acceptance_rule()
    {
        // Four separable facts, each load-bearing for a second engine: the claim is required (not
        // optional-and-ignored), `suite` is the cross-engine value, a verifier accepts its own id
        // OR `suite` — the clause that stops a suite licence being rejected — and the rejection
        // rides the `bad-claims:<claim>` reason §5 step 7 already returns.
        string row = Row(Section(Doc(Fs15), ClaimsHeading), "| `aud` |");

        Assert.Equal("yes", Cell(row, 3));

        Assert.True(
            row.Contains("`sheets`", StringComparison.Ordinal)
            && row.Contains("`suite`", StringComparison.Ordinal),
            $"FS-15 §2's `aud` row no longer names both licence-format v1 values: {row}");

        Assert.True(
            row.Contains("its own product id", StringComparison.Ordinal)
            && row.Contains("**or**", StringComparison.Ordinal),
            "FS-15 §2's `aud` row no longer states that a verifier accepts its own product id "
            + $"or `suite`, which is the whole cross-engine contract: {row}");

        Assert.True(
            row.Contains("bad-claims:aud", StringComparison.Ordinal),
            "FS-15 §2's `aud` row no longer names `bad-claims:aud` as what any other value "
            + $"produces, so the row states an acceptance rule with no stated rejection: {row}");
    }

    [Fact]
    public void A_bad_aud_claim_fails_through_the_existing_claim_failure_code()
    {
        // The product audience gets no bespoke failure path: it rides the `bad-claims:<claim>`
        // reason and the W9004 row already in §14, so the CLI/report surface needs no new wiring.
        string doc = Doc(Fs15);
        string step = Step(Section(doc, VerifyHeading), 7);

        Assert.True(
            step.Contains("bad-claims:aud", StringComparison.Ordinal),
            $"FS-15 §5 step 7 no longer names `bad-claims:aud` as the failure reason: {step}");

        Assert.True(
            step.Contains("W9004", StringComparison.Ordinal),
            "FS-15 §5 step 7 no longer routes the `aud` failure through W9004, the claim-"
            + $"validation code §14 already defines: {step}");

        Assert.True(
            Row(Section(doc, "## 14. Warning codes"), "| W9004 |")
                .Contains("{claim}", StringComparison.Ordinal),
            "FS-15 §14's W9004 template no longer carries the {claim} placeholder that "
            + "`bad-claims:aud` is surfaced through.");
    }

    [Fact]
    public void Section_15_pins_a_fixture_for_every_aud_outcome()
    {
        // One accepting vector and one rejecting one are what a rider child has to author. Losing
        // the accepting case would let an over-strict verifier (own id only, no `suite`) pass every
        // test it has; losing the rejecting one would do the same for a verifier that accepts any
        // audience at all. `aud` needs no missing-claim vector — §2 has always required it, so the
        // required-claim path already covers absence.
        string fixtures = Section(Doc(Fs15), FixturesHeading);

        (string Fixture, string Outcome)[] expected =
        [
            ("LIC/aud-suite", "Licensed"),
            ("LIC/aud-unknown", "bad-claims:aud"),
        ];

        foreach ((string fixture, string outcome) in expected)
        {
            string row = Row(fixtures, $"`{fixture}`");

            Assert.True(
                row.Contains(outcome, StringComparison.Ordinal),
                $"FS-15 §15's `{fixture}` row no longer states the outcome '{outcome}': {row}");
        }

        // And the superseded names must not come back: a rider child authoring `LIC/product-*`
        // would be signing vectors for a claim no minted licence carries.
        string[] superseded =
        [
            .. fixtures
                .Split('\n')
                .Where(line => line.StartsWith('|'))
                .Where(line => line.Contains("LIC/product-", StringComparison.Ordinal)),
        ];

        Assert.True(
            superseded.Length == 0,
            "FS-15 §15 lists fixtures for the superseded `product` claim, which the audience "
            + $"amendment replaced with `LIC/aud-*` ({string.Join(" || ", superseded)}).");
    }

    [Fact]
    public void Com_10_traceability_carries_the_aud_claim_and_its_values()
    {
        // §16 is the URS-facing restatement, and it named `aud` nowhere for as long as `aud` was a
        // fixed audience string rather than a licence property COM-10 traces. Redefining it as the
        // product audience is exactly what puts it in scope, so COM-10 must carry it and its values.
        string com10 = Line(Section(Doc(Fs15), TraceabilityHeading), "- **COM-10**");

        Assert.True(
            com10.Contains("`aud`", StringComparison.Ordinal)
            && com10.Contains("`sheets`", StringComparison.Ordinal)
            && com10.Contains("`suite`", StringComparison.Ordinal),
            "FS-15 §16's COM-10 claim enumeration no longer lists `aud` with its allowed values, "
            + $"so it describes the pre-amendment claim set: {com10}");
    }

    [Fact]
    public void License_info_renders_the_same_audience_the_example_payload_carries()
    {
        // §10's block and §2's payload are two renderings of one licence, and the `Product:` line
        // renders no claim of its own — it renders `aud`. Nothing but this stops the display line
        // showing a value §2 never mints.
        string doc = Doc(Fs15);
        string info = Section(doc, InfoHeading);

        string rendered = Line(info, "Product:").Split(':')[1].Trim();
        string claimed = Claim(JsonBlock(Section(doc, ClaimsHeading)), "aud");

        Assert.Equal(claimed, rendered);

        // The suite case is user-visible too: a licence valid for every engine must not render
        // identically to one scoped to this engine alone.
        Assert.True(
            Line(info, "Variants:").Contains("`Product: suite`", StringComparison.Ordinal),
            "FS-15 §10's variants sentence no longer states how a suite-scoped licence renders, "
            + "so the `LIC/aud-suite` fixture's display assertion has nothing normative "
            + "behind it.");
    }

    [Fact]
    public void No_trace_of_the_superseded_product_claim_survives_in_the_module()
    {
        // The amendment redefined a claim that already existed rather than adding one, so the
        // failure mode is residue rather than omission: a leftover table row, example member,
        // failure reason or fixture name would make FS-15 require a claim FS-18's mint never
        // writes, and a verifier built from this text would reject every real licence. Scoped to
        // the FS module deliberately — the internal review history records the superseded
        // story and is right to.
        string doc = Doc(Fs15);

        string[] residue =
        [
            .. SupersededProductClaimSpellings
                .Where(token => doc.Contains(token, StringComparison.Ordinal)),
        ];

        Assert.True(
            residue.Length == 0,
            $"{Fs15} still carries the superseded `product` claim ({string.Join(", ", residue)}). "
            + "The discriminator is `aud`, the product audience (§2); the word \"product\" in prose "
            + "(\"product audience\", \"product id\", the `Product:` display line) is legitimate and "
            + "is not what this gate matches.");
    }

    [Fact]
    public void The_embedded_community_licence_is_minted_with_an_audience_not_a_product()
    {
        // §8.2 is the one place FS-15 itself names the claims of a licence it mints, and it writes
        // them as prose assignments (`aud = "sheets"`) rather than JSON members — so none of the
        // four spellings the residue sweep above matches can see it. That is a real blind spot and
        // not a theoretical one: this is the licence every community-tier library user runs on, and
        // a §8.2 that reverted to `product = "sheets"` would tell whoever mints the embedded
        // resource to stamp a claim §2 no longer defines, producing a resource this engine's own
        // verifier scores `bad-claims:aud` for having no audience at all.
        string community = Section(Doc(Fs15), CommunityHeading);

        Assert.True(
            community.Contains("`aud = \"sheets\"`", StringComparison.Ordinal),
            "FS-15 §8.2 no longer mints the embedded community licence with an `aud` of "
            + $"`sheets`, so the one licence the SDK ships is unscoped: {community}");

        Assert.True(
            !community.Contains("product = ", StringComparison.Ordinal),
            "FS-15 §8.2 assigns a `product` claim when minting the embedded community licence. "
            + "The discriminator is `aud` (§2); a `product` assignment here is superseded residue "
            + $"the §2/§5/§15/§16 sweep cannot see, because it is prose, not JSON: {community}");
    }

    [Fact]
    public void Unknown_extra_claims_stay_ignored_so_a_stray_product_member_is_never_consulted()
    {
        // This sentence is load-bearing in a way it does not look: it is the whole normative basis
        // for a verifier ignoring rather than rejecting a payload that carries a `product` member.
        // Licences minted before the amendment settled, or by any future service that copies the
        // superseded shape, are exactly such payloads — and §2 is what says the extra member costs
        // them nothing. Lose the sentence and a verifier may legitimately reject them, which is the
        // failure this whole amendment exists to prevent, arriving by the back door.
        Assert.True(
            Section(Doc(Fs15), ClaimsHeading)
                .Contains("Unknown extra claims are ignored", StringComparison.Ordinal),
            "FS-15 §2 no longer states that unknown extra claims are ignored, so nothing normative "
            + "says a payload carrying a superseded `product` member still verifies.");
    }

    /// <summary>The claims §2's table marks required, in table order, without their backticks.</summary>
    /// <param name="doc">The full FS-15 text.</param>
    /// <returns>The required claim names.</returns>
    private static string[] RequiredClaims(string doc) =>
        [
            .. Section(doc, ClaimsHeading)
                .Split('\n')
                .Where(line => line.StartsWith("| `", StringComparison.Ordinal))
                .Where(line => Cell(line, 3) == "yes")
                .Select(line => Cell(line, 1).Trim('`')),
        ];

    /// <summary>The value of a string claim in a JSON example block.</summary>
    /// <param name="json">The fenced block's contents.</param>
    /// <param name="claim">The claim name.</param>
    /// <returns>The claim's literal value.</returns>
    private static string Claim(string json, string claim)
    {
        string needle = $"\"{claim}\":";
        int start = json.IndexOf(needle, StringComparison.Ordinal);
        Assert.True(start >= 0, $"The example payload has no `{claim}` claim.");

        string rest = json[(start + needle.Length)..];
        return rest[..rest.IndexOf('\n', StringComparison.Ordinal)].Trim().Trim(',').Trim('"');
    }

    /// <summary>The contents of the first fenced <c>json</c> block in a section.</summary>
    /// <param name="section">The section text.</param>
    /// <returns>The block's contents, without its fences.</returns>
    private static string JsonBlock(string section)
    {
        const string Fence = "```json";

        int start = section.IndexOf(Fence, StringComparison.Ordinal);
        Assert.True(start >= 0, "The section no longer contains a fenced JSON example.");

        start += Fence.Length;
        int end = section.IndexOf("```", start, StringComparison.Ordinal);
        Assert.True(end > start, "The section's fenced JSON example is unterminated.");

        return section[start..end];
    }

    /// <summary>The numbered step of an ordered list written at the left margin.</summary>
    /// <param name="section">The section text.</param>
    /// <param name="number">The step number.</param>
    /// <returns>The step's line.</returns>
    private static string Step(string section, int number) =>
        Line(section, $"{number}. ");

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

    /// <summary>
    /// The one match, failing by name when there is none or more than one. <c>Single</c> throws
    /// "Sequence contains no matching element", which tells whoever broke the gate nothing about
    /// which row or line went missing — the only thing they need to know.
    /// </summary>
    /// <param name="matches">The candidate lines.</param>
    /// <param name="sought">What was being looked for, for the failure message.</param>
    /// <returns>The single match.</returns>
    private static string Only(string[] matches, string sought)
    {
        Assert.True(
            matches.Length == 1,
            matches.Length == 0
                ? $"{Fs15} no longer has {sought}."
                : $"{Fs15} has {matches.Length} of {sought}, so the gate cannot tell which is "
                    + $"normative ({string.Join(" || ", matches)}).");

        return matches[0];
    }

    /// <summary>
    /// One cell of a markdown table row. Only indices left of the rule column are safe: a rule
    /// cell may contain escaped pipes (§2's `tier` row does), which this split does not honour.
    /// </summary>
    /// <param name="row">The row's line.</param>
    /// <param name="index">The pipe-delimited field index.</param>
    /// <returns>The cell's trimmed text.</returns>
    private static string Cell(string row, int index)
    {
        string[] cells = row.Split('|');
        Assert.True(cells.Length > index, $"Row has no cell {index}: {row}");

        return cells[index].Trim();
    }

    /// <summary>The text of one <c>##</c> section, up to the next one.</summary>
    /// <param name="markdown">The full document.</param>
    /// <param name="heading">The section's exact heading line.</param>
    /// <returns>The section text, heading included.</returns>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{Fs15} has no section '{heading}'.");

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));
}
