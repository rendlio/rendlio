using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The documents that describe this lane still describe it — including the half of the pipeline
/// that is deliberately not in this repository.
/// </summary>
/// <remarks>
/// The upload leg is the part with no code to go red. Nothing in this tree runs it, nothing in this
/// tree can test it, and the only thing standing between "documented boundary" and "forgotten step"
/// is prose that somebody has to keep. So the prose is held to the artefacts it describes.
/// </remarks>
public sealed partial class LaneDocumentationTests
{
    [Fact]
    public void The_lane_readme_documents_both_verbs_and_every_option_the_tool_reads()
    {
        // A README that lost an option is a README that describes a different tool. These are the
        // names a release engineer types and the variables ops sets.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);

        foreach (string token in new[]
        {
            "generate", "fixtures",
            "--out", "--cli", "--kind", "--base", "--fixtures", "--schema",
            "CLI_UNDER_TEST", CliKinds.EnvironmentVariable, "PLAY_SAMPLES_BASE_URL",
        })
        {
            readme.ShouldContain(token, Case.Sensitive);
        }
    }

    [Fact]
    public void The_lane_readme_records_the_ops_half_and_why_it_is_not_here()
    {
        // FS-16 §3.3 asks for an upload to a public-read container with long-lived cache headers,
        // and this repository deliberately does not do it: engine-repo CI has no Azure identity and
        // must not acquire one. A boundary nobody wrote down is a boundary somebody closes by
        // adding a credential to a workflow.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);

        readme.ShouldContain("The ops half", Case.Sensitive);
        readme.ShouldContain("public-read", Case.Sensitive);
        readme.ShouldContain("Cache-Control: public, max-age=31536000, immutable", Case.Sensitive);
        readme.ShouldContain("AZURE-CI-WIRING", Case.Sensitive);
        readme.ShouldContain("PLAY_SAMPLES_BASE_URL", Case.Sensitive);
    }

    [Fact]
    public void The_lane_readme_states_the_placeholder_rule_and_the_swap_day_coordination()
    {
        string readme = LaneFiles.ReadText(LaneFiles.Readme);

        readme.ShouldContain("PLACEHOLDER", Case.Sensitive);
        readme.ShouldContain("swap day", Case.Sensitive);
        readme.ShouldContain("B1", Case.Sensitive);
    }

    [Fact]
    public void The_lane_readme_quotes_the_marker_the_generator_actually_writes()
    {
        // The marker is a string constant and the README quotes it. A reworded constant with a
        // stale quotation beside it is how a reader ends up looking for text the gallery no longer
        // carries — and this is the text the playground-api suite keys its tripwire on.
        string readme = LaneFiles.ReadText(LaneFiles.Readme).Replace("\n> ", " ", StringComparison.Ordinal);

        readme.ShouldContain(
            GalleryDocument.PlaceholderMarker.Trim(),
            Case.Sensitive,
            "the README quotes a placeholder marker the generator does not write");
    }

    [Fact]
    public void The_apps_readme_lane_map_names_this_lane_and_its_ops_boundary()
    {
        // apps/README.md is the map somebody reads to find out what is in this tree. A lane missing
        // from it is a lane nobody routes reviews for or looks for the pipeline in.
        string readme = LaneFiles.ReadText(Path.Combine(LaneFiles.Root, "apps", "README.md"));

        readme.ShouldContain("`apps/playground-samples/`", Case.Sensitive);
        readme.ShouldContain("B2-17", Case.Sensitive);
        readme.ShouldContain("The upload is not in this repository", Case.Sensitive);
    }

    [Fact]
    public void Code_ownership_routes_this_lane_to_the_playground_team()
    {
        // CODEOWNERS is last-match-wins and this tree has no `/apps/` catch-all on purpose, so a
        // lane with no line of its own falls back to the repository-wide owner — which routes a
        // Lane B review to the engine lead.
        string owners = LaneFiles.ReadText(Path.Combine(LaneFiles.Root, ".github", "CODEOWNERS"));

        owners.ShouldContain("/apps/playground-samples/", Case.Sensitive);
    }

    [Fact]
    public void The_publish_workflow_builds_the_gallery_before_it_pushes_the_image()
    {
        // The generator is a gate: it refuses an unvalidatable report, an unsupported-content
        // convert and a missing W9001. A gate that ran after the push would be a report on an image
        // already in the registry.
        string workflow = Executable(LaneFiles.ReadText(LaneFiles.PublishWorkflow));

        int generate = workflow.IndexOf(
            "generate --out artifacts/samples",
            StringComparison.Ordinal);
        int push = workflow.IndexOf("docker push \"$IMAGE:$GITHUB_SHA\"", StringComparison.Ordinal);

        generate.ShouldBeGreaterThan(0, "apps-publish.yml no longer builds the sample gallery.");
        push.ShouldBeGreaterThan(0, "apps-publish.yml no longer pushes the image.");
        push.ShouldBeGreaterThan(
            generate,
            "the push now happens before the gallery is built, so a release that cannot produce an "
            + "honest gallery would ship anyway.");
    }

    [Fact]
    public void The_publish_workflow_runs_the_generator_against_the_image_it_is_about_to_push()
    {
        // "Same CLI" (FS-16 §3.3) is only true if the binary comes OUT of the
        // gated image. A `dotnet run` against a locally built stub would satisfy every other
        // assertion here and produce a gallery from a binary nobody ships.
        string workflow = Executable(LaneFiles.ReadText(LaneFiles.PublishWorkflow));

        workflow.ShouldContain("docker create \"$WORKER_TAG\"", Case.Sensitive);
        workflow.ShouldContain("/opt/rendlio/.", Case.Sensitive);
        workflow.ShouldContain("--cli \"$CLI_UNDER_TEST\"", Case.Sensitive);
    }

    [Fact]
    public void The_publish_workflow_marks_the_gallery_and_uploads_it_whole()
    {
        string workflow = Executable(LaneFiles.ReadText(LaneFiles.PublishWorkflow));

        workflow.ShouldContain(
            "--kind " + CliKinds.StubName,
            Case.Sensitive,
            "the publish no longer passes a kind, so the marking depends on an environment nobody "
            + "wrote down. At swap day this becomes `real` in the same commit that replaces the "
            + "binary in the image.");

        workflow.ShouldContain("name: samples-gallery", Case.Sensitive);
        workflow.ShouldContain(
            "if-no-files-found: error",
            Case.Sensitive,
            "a silently empty artifact reads as evidence that a gallery was produced");
    }

    [Fact]
    public void The_publish_workflow_checks_for_the_document_the_generator_actually_writes()
    {
        // The step's own belt-and-braces line — `test -s artifacts/samples/<name>` — is what stops
        // a generator that reported success and wrote nothing from reading as a built gallery. It
        // names the file as a literal where the generator names it as a constant, so a rename would
        // leave the release failing on a message about an empty gallery that was in fact written.
        string workflow = Executable(LaneFiles.ReadText(LaneFiles.PublishWorkflow));

        workflow.ShouldContain(
            "artifacts/samples/" + GalleryDocument.DocumentFileName,
            Case.Sensitive,
            "apps-publish.yml checks for a gallery document the generator does not write");
    }

    [Fact]
    public void The_readme_names_the_environment_the_conversion_actually_runs_in()
    {
        // The publish lifts the CLI out of the image and runs it on the RUNNER. "Same CLI" survives
        // that and "same environment" does not — inert while the worker base installs no fonts and
        // the stub renders nothing, and not inert at swap day. Everything else of this kind in this
        // lane is named in the README (the ops boundary, the timings exception, the directory
        // choice, what the stub PDFs contain), so a departure from the tracked scope left unnamed
        // would be the one gap in a document that has no others.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);

        readme.ShouldContain("Same CLI, *not* the same environment", Case.Sensitive);
        readme.ShouldContain("docker cp", Case.Sensitive);
        readme.ShouldContain("swap day", Case.Sensitive);

        // And the workflow points at that section rather than restating it, so the two cannot drift.
        LaneFiles.ReadText(LaneFiles.PublishWorkflow).ShouldContain(
            "Same CLI, not the same environment",
            Case.Sensitive,
            "the publish step no longer points at the README section that explains why it lifts the "
            + "binary out of the image instead of running it inside");
    }

    [Fact]
    public void The_publish_workflow_still_takes_no_cloud_credential()
    {
        // The step this lane added is the one most likely to grow an upload, because uploading is
        // the obvious next thing to do with the tree it just built. It must not: deploys run from
        // the ops repository through its own identities.
        string workflow = LaneFiles.ReadText(LaneFiles.PublishWorkflow);

        foreach (string forbidden in new[] { "azure/login", "AZURE_CLIENT", "client-secret", "az storage" })
        {
            workflow.ShouldNotContain(
                forbidden,
                Case.Insensitive,
                $"apps-publish.yml wires '{forbidden}'. Uploading the gallery is the ops repository's "
                + "step; this workflow produces the artifact and stops.");
        }
    }

    [Fact]
    public void The_lane_readme_states_the_measured_co_tenancy_budget_and_its_symptoms()
    {
        // A measured number that lives only in a findings document is a number the next person
        // re-derives, and this one costs a day of cells to re-take. So it is written down where
        // somebody about to launch a dozen runs would look, and held here.
        //
        // The budget and BOTH of its symptoms are required: an over-subscribed machine reaches
        // this suite as a reset AND as a host that never connects, and a reader who knows only the
        // first reads the second as a crashed assembly. The count is asserted as a sentence rather
        // than by parsing the table — the table is the evidence and the sentence is the rule.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);

        readme.ShouldContain("how many copies one machine takes", Case.Sensitive);
        readme.ShouldContain(
            "**Eight**, and the budget counts every test host on the machine",
            Case.Sensitive,
            "the co-tenancy budget RE-695 measured is no longer stated in the README");
        readme.ShouldContain("forcibly closed by the remote host", Case.Sensitive);
        readme.ShouldContain(
            "failed to connect to testhost process after 90 seconds",
            Case.Sensitive,
            "the README no longer names the second symptom, which costs whole hosts rather than "
            + "rows and is the one that reads as a crashed assembly");

        // And the cap in xunit.runner.json is NOT that budget — a reader who conflated them would
        // change the wrong number. LocalAssetServerGuardTests holds the cap itself.
        readme.ShouldNotContain("maxParallelThreads", Case.Sensitive);
    }

    [Fact]
    public void The_fixture_remarks_state_the_same_co_tenancy_budget_as_the_readme()
    {
        // The measurement is written down TWICE on purpose — as policy in the README and as detail
        // in LocalAssetServer's remarks, which the README's own last line points at. Two copies of
        // a number is how one of them goes stale, and this file's remarks are the repeat offender
        // for exactly that: they have carried a wrong collection cardinal and a wrong assembly row
        // count before now, each caught by a person reading the diff rather than by a red.
        //
        // So the README is the source and the remarks are checked against it: the budget word is
        // LIFTED out of the README and looked for in the fixture, which means the row cannot pass
        // with the two documents naming different numbers. A pair of independent literals would.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);
        string fixtureSource = LaneFiles.ReadText(LaneFiles.LocalAssetServerSource);

        Match budget = StatedBudget().Match(readme);
        budget.Success.ShouldBeTrue(
            "the README no longer states the co-tenancy budget as a bolded word in front of the "
            + "sentence that scopes it, so there is nothing to hold the fixture's copy to");

        fixtureSource.ShouldContain(
            "budget is therefore " + budget.Groups["budget"].Value.ToLowerInvariant(),
            Case.Sensitive,
            $"the README's budget is '{budget.Groups["budget"].Value}' and LocalAssetServer's "
            + "remarks state a different one. They are the same measurement; a reader who opens the "
            + "class the README sends them to must not find a number the README has moved past.");

        // The sharpest datum of the round is duplicated the same way — ten processes inside a
        // fraction of a second is what rules out every per-connection explanation, and it is
        // quoted in both documents.
        Match burst = BurstSpread().Match(readme);
        burst.Success.ShouldBeTrue(
            "the README no longer quotes the burst spread, which is the evidence that the tear-down "
            + "is not this fixture's to decline");

        fixtureSource.ShouldContain(
            burst.Groups["spread"].Value + " ms",
            Case.Sensitive,
            $"the README times the burst at {burst.Groups["spread"].Value} ms and the remarks time "
            + "it at something else");

        // And the pointer itself: the remarks name the README by path, so a moved document has to
        // be a red here rather than a reference that reads fine and resolves to nothing. The path
        // comes off LaneFiles, so it moves when the file does.
        fixtureSource.ShouldContain(
            Path.GetRelativePath(LaneFiles.Root, LaneFiles.Readme).Replace('\\', '/'),
            Case.Sensitive,
            "LocalAssetServer's remarks no longer point at the document that carries the budget");
    }

    [Fact]
    public void The_lane_readme_names_the_mechanism_the_reset_actually_is()
    {
        // RE-824 read the stack's own trace of one of those bursts, and it contradicted the reading
        // the README carried for three rounds: the reset is the SENDING side's TCP stack giving up
        // on a segment nobody acknowledged, not something tearing connections down. A document that
        // stops at "the connection went away" sends the next reader hunting a tear-down there is
        // none of — which is what the three rounds before this one did.
        //
        // Both halves are required. The abort alone reads as a machine that is merely slow; the
        // drop alone reads as ordinary congestion. It is the pair — a retransmission ladder expiring
        // over packets discarded one loopback hop away — that names the defect.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);

        readme.ShouldContain(
            "terminating: retransmission timeout expired",
            Case.Sensitive,
            "the README no longer quotes the abort the stack names, which is the whole mechanism");
        readme.ShouldContain(
            "Bad source address",
            Case.Sensitive,
            "the README no longer names the drop that starts the ladder, so the abort in it reads "
            + "as a slow machine rather than as packets going missing on loopback");
        readme.ShouldContain("minimum-RTO ladder", Case.Sensitive);

        // And the correction itself. Losing this clause puts the document back on the claim three
        // rounds spent measuring, with a fourth round's evidence sitting unused beside it.
        readme.ShouldContain(
            "burst of dropped packets rather than of tear-downs",
            Case.Sensitive,
            "the README no longer states that the burst is of losses and not of tear-downs");
    }

    [Fact]
    public void The_fixture_remarks_state_the_same_ladder_as_the_readme()
    {
        // A third measurement now written down twice, and held the same way the budget above is:
        // LIFTED out of the README and looked for in the fixture, so the row cannot pass with the
        // two documents naming different delays. A pair of independent literals would.
        //
        // Why this number earns a row of its own: it is the one that says every instant the earlier
        // rounds measured is late, and by how much. A reader who has the mechanism but not the delay
        // would go on sampling the machine at the moment the rows fail, which is 18-odd seconds
        // after the only moment that explains them.
        string readme = LaneFiles.ReadText(LaneFiles.Readme);
        string fixtureSource = LaneFiles.ReadText(LaneFiles.LocalAssetServerSource);

        Match ladder = StatedLadder().Match(readme);
        ladder.Success.ShouldBeTrue(
            "the README no longer states how long the retransmission ladder takes, which is the "
            + "number that turns a burst of losses into a burst of failures one delay later");

        fixtureSource.ShouldContain(
            ladder.Groups["seconds"].Value + " seconds",
            Case.Sensitive,
            $"the README puts the ladder at {ladder.Groups["seconds"].Value} s and "
            + "LocalAssetServer's remarks put it at something else. They are one measurement, and "
            + "the remarks are where the README sends a reader for the detail.");

        // The ladder is only HALF the rewind, and the missing half is what round 1 of the review
        // caught: a row instant is one further delay out again, and that one is teardown rather
        // than the stack. Offering the ladder as the whole rewind points the next probe up to a
        // minute wide of the moment — the same class of error as the reading this round replaced,
        // committed by the document that replaced it. So the second delay is held too.
        readme.ShouldContain(
            "has to rewind both delays",
            Case.Sensitive,
            "the README offers the ladder as the whole rewind again. A row instant is later than "
            + "the abort by a teardown lag measured at 1.1 s to about 51 s, so a reader who "
            + "rewinds only the ladder lands short by up to a minute.");
        readme.ShouldContain("teardown lag", Case.Sensitive);
    }

    [Fact]
    public void The_ladder_both_documents_conclude_is_the_one_they_measured()
    {
        // The row above holds the CONCLUSION — a bolded 18.65 s — in both documents and against
        // each other. Nothing held the measurement it is drawn from, and this round wrote that
        // into both documents too: a millisecond range over a connection count and a process
        // count, once in the README and once in the remarks. Three reasons it is held here.
        //
        // It is two more independent literals in the two documents this lane has already watched
        // drift twice, and LaneFiles' remarks name both occasions. It is the EVIDENCE for the
        // bolded figure, so a range that moves without the figure leaves a document that disproves
        // its own conclusion. And "a machine constant" is a claim about the SPREAD over connections
        // and processes: a reader who finds 24 and 16 can weigh it, and one who finds the counts
        // gone cannot.
        //
        // The last assertion is the one no string comparison can make. Two documents can agree
        // with each other perfectly and still contradict the measurement, so the figure is required
        // to fall INSIDE the range it is the average of.
        string readme = Prose(LaneFiles.ReadText(LaneFiles.Readme));
        string remarks = Prose(LaneFiles.ReadText(LaneFiles.LocalAssetServerSource));

        Match measured = MeasuredLadder().Match(readme);
        measured.Success.ShouldBeTrue(
            "the README no longer states the ladder as a millisecond range over a connection and "
            + "a process count, which is the evidence the bolded figure beside it is drawn from");

        Match copied = MeasuredLadder().Match(remarks);
        copied.Success.ShouldBeTrue(
            "LocalAssetServer's remarks no longer state the ladder measurement the README sends a "
            + "reader to them for");

        foreach (string field in new[] { "min", "max", "connections", "processes" })
        {
            copied.Groups[field].Value.ShouldBe(
                measured.Groups[field].Value,
                $"the README's ladder measurement puts {field} at {measured.Groups[field].Value} "
                + $"and LocalAssetServer's remarks put it at {copied.Groups[field].Value}. It is "
                + "one measurement written twice.");
        }

        // And the conclusion against its own evidence, in milliseconds so the two compare.
        Match concluded = StatedLadder().Match(readme);
        concluded.Success.ShouldBeTrue(
            "the README no longer states the ladder as a bolded figure, so there is nothing to "
            + "check the range against");

        decimal stated = decimal.Parse(
            concluded.Groups["seconds"].Value, CultureInfo.InvariantCulture) * 1000m;

        stated.ShouldBeInRange(
            Milliseconds(measured.Groups["min"].Value),
            Milliseconds(measured.Groups["max"].Value),
            $"the README concludes {concluded.Groups["seconds"].Value} s from a measured "
            + $"{measured.Groups["min"].Value}–{measured.Groups["max"].Value} ms. A figure "
            + "outside its own range is either a re-measurement that updated one number or "
            + "arithmetic nobody re-did, and both send the next probe to the wrong instant.");
    }

    [Fact]
    public void The_committed_served_document_is_real_engine_output_and_still_host_free()
    {
        // Until 2026-12-04 this row held the served document to the placeholder marker, because the
        // flip was swap day's to make with B1. The document now carries real engine output (the
        // playground-api README says whose), so what this row notices is the reverse mistake — a
        // stub-built gallery committed over it — and the one property that did not move: no host.
        string document = LaneFiles.ReadText(LaneFiles.ServedDocument);

        document.ShouldNotContain("PLACEHOLDER", Case.Sensitive);
        document.ShouldNotContain("https://", Case.Sensitive);
    }

    /// <summary>
    /// The co-tenancy budget as the README states it: a bolded word, then the sentence that says
    /// what it counts.
    /// </summary>
    /// <returns>The matcher, with the number word in <c>budget</c>.</returns>
    /// <remarks>
    /// Anchored on the scoping clause rather than on the word alone, because "eight" appears three
    /// more times in that section as prose — a matcher that took the first one would be pinning an
    /// argument for the number instead of the number.
    /// </remarks>
    [GeneratedRegex(
        @"\*\*(?<budget>[A-Z][a-z]+)\*\*, and the budget counts every test host on the machine",
        RegexOptions.CultureInvariant)]
    private static partial Regex StatedBudget();

    /// <summary>The window the README times the burst at.</summary>
    /// <returns>The matcher, with the milliseconds in <c>spread</c>.</returns>
    [GeneratedRegex(
        @"different processes within (?<spread>[0-9]+) ms",
        RegexOptions.CultureInvariant)]
    private static partial Regex BurstSpread();

    /// <summary>
    /// How long the README says the retransmission ladder takes, as a bolded number in front of the
    /// clause naming the two events it is the delay BETWEEN.
    /// </summary>
    /// <returns>The matcher, with the seconds in <c>seconds</c>.</returns>
    /// <remarks>
    /// Anchored on that clause rather than on the number alone: the same figure appears in the
    /// section as a millisecond range too, and a matcher that took the first number it saw would be
    /// pinning the evidence instead of the conclusion drawn from it.
    /// <para>The clause names <b>loss to abort</b> and not "the instant that caused it", which is a
    /// correction rather than a rewording. A row instant is one delay further out again — teardown,
    /// measured at 1.1 s to about 51 s — so a document that offered this figure as the whole rewind
    /// would send a reader to the wrong moment by up to a minute, which is the specific failure this
    /// section exists to stop. The anchor moves with the meaning so the two cannot drift apart.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"\*\*(?<seconds>[0-9]+\.[0-9]+)\*\* seconds after the loss that caused it",
        RegexOptions.CultureInvariant)]
    private static partial Regex StatedLadder();

    /// <summary>
    /// The ladder as the documents MEASURED it: a millisecond range over a connection count and a
    /// process count.
    /// </summary>
    /// <returns>
    /// The matcher, with <c>min</c>, <c>max</c>, <c>connections</c> and <c>processes</c>.
    /// </returns>
    /// <remarks>
    /// The dash and the preposition are both loose — an en dash in the README against a hyphen in
    /// the remarks, "over" against "across" — because what this row is about is the four numbers,
    /// and requiring the two documents to word one sentence identically would be a pin on
    /// typesetting that reddens for a copy-edit.
    /// </remarks>
    [GeneratedRegex(
        @"(?<min>[0-9,]+)\p{Pd}(?<max>[0-9,]+) ms (?:over|across) (?<connections>[0-9]+) "
        + @"connections in (?<processes>[0-9]+) processes",
        RegexOptions.CultureInvariant)]
    private static partial Regex MeasuredLadder();

    /// <summary>Doc-comment markers and runs of whitespace, as one token.</summary>
    /// <returns>The matcher.</returns>
    [GeneratedRegex(@"(?:\s|///)+", RegexOptions.CultureInvariant)]
    private static partial Regex ProseBreaks();

    /// <summary>Milliseconds as the documents write them, with a thousands separator.</summary>
    /// <param name="written">The number as it appears in the prose.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// The provider is explicit rather than ambient. <c>InvariantGlobalization</c> is on for every
    /// executable in this repository (<c>Directory.Build.props</c>), so a test process cannot in
    /// fact hold a culture whose group separator is anything else — which makes an ambient parse
    /// here correct today and correct for a reason that is not this row's to rely on.
    /// </remarks>
    private static decimal Milliseconds(string written) =>
        decimal.Parse(written, NumberStyles.AllowThousands, CultureInfo.InvariantCulture);

    /// <summary>
    /// Prose as a reader sees it: doc-comment markers dropped and every run of whitespace collapsed
    /// to one space, so a clause spanning a wrap is still one clause.
    /// </summary>
    /// <param name="text">A document, or a source file whose remarks are one.</param>
    /// <returns>The text on a single line.</returns>
    /// <remarks>
    /// The rows above search the raw text, and round 1 of this round's own review found the cost of
    /// that: a figure the pin could not reach because the line broke between the number and its
    /// unit. A wrap is a typesetting decision and the numbers are this row's subject, so it reads
    /// through one. The row beside it still holds the README's wrap, which is the right division —
    /// the two documents must agree in words a reader can find, and the numbers must agree whatever
    /// the wrap.
    /// </remarks>
    private static string Prose(string text) => ProseBreaks().Replace(text, " ");

    /// <summary>The text with whole-line comments removed, so a header may name what it forbids.</summary>
    private static string Executable(string workflow) =>
        string.Join(
            '\n',
            workflow.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));
}
