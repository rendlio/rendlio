using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Samples;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The lane's own documentation, held against the running code.
/// </summary>
/// <remarks>
/// The README is the developer-facing half of FS-16 §3, and its <c>curl</c> blocks are what somebody
/// copies. Nothing else in this suite compares the two, so a renamed field or a changed code would
/// otherwise leave the README documenting a response nobody receives.
/// </remarks>
public sealed partial class LaneDocumentationTests
{
    /// <summary>
    /// Every <c>PLAY_*</c> setting the service reads. One roster, checked in both directions below.
    /// </summary>
    private static readonly string[] SettingKeys =
    [
        PlaygroundSettings.EnabledKey,
        PlaygroundSettings.CorsOriginsKey,
        PlaygroundSettings.SamplesBaseUrlKey,
        PlaygroundSettings.RateLimitsTableKey,
        PlaygroundSettings.JobsQueueKey,
        PlaygroundSettings.RatePerHourKey,
        PlaygroundSettings.RatePerDayKey,
        PlaygroundSettings.ClientIpHeaderKey,
        PlaygroundSettings.StorageAccountKey,
        PlaygroundSettings.StorageEmulatorKey,

        // Not PlaygroundSettings members: the FS-16 §9 exporter's two settings are read by the
        // shared Rendlio.Playground.Telemetry, because the converter worker and the jobs read the
        // same two. They are still PLAY_* names this service reads, so they belong on this roster —
        // which is what the README-completeness rows below check in both directions.
        PlaygroundTelemetrySettings.EndpointKey,
        PlaygroundTelemetrySettings.ProtocolKey,
    ];

    [Fact]
    public void Every_setting_the_service_reads_is_documented_in_the_readme()
    {
        // A PLAY_* key that exists in code and nowhere in the README is a setting an operator
        // cannot know to set — and the kill switch in particular is an incident-response lever.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        foreach (string key in SettingKeys)
        {
            readme.ShouldContain(key, Case.Sensitive);
        }
    }

    [Fact]
    public void The_readme_documents_no_setting_the_service_does_not_read()
    {
        // The other direction: a documented PLAY_* key nobody reads is an operator setting a value
        // that does nothing.
        string[] documented = [.. LaneFiles.ReadText(LaneFiles.ReadmeRelativePath)
            .Split([' ', '\n', '`', '(', ')', ',', '=', '"', ':', '*'], StringSplitOptions.RemoveEmptyEntries)
            // "PLAY_*" — the namespace itself, written as prose — tokenises to the bare prefix.
            .Where(word => word.StartsWith("PLAY_", StringComparison.Ordinal) && word.Length > "PLAY_".Length)
            .Distinct(StringComparer.Ordinal)];

        documented.Order(StringComparer.Ordinal).ShouldBe([.. SettingKeys.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void The_readme_documents_the_one_setting_that_is_not_a_PLAY_name()
    {
        // TURNSTILE_SECRET_KEY is deliberately outside the PLAY_* family — that namespace is this
        // lane's operational switches and none of them may be a secret — so the roster above cannot
        // see it and nothing else would notice it going undocumented. It is the one setting whose
        // absence silently refuses every upload, which makes it the one an operator most needs to
        // find in here.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain(Turnstile.TurnstileVerifier.SecretKeySetting, Case.Sensitive);
        readme.ShouldNotContain("PLAY_TURNSTILE", Case.Sensitive);
    }

    [Fact]
    public void No_file_in_this_lane_names_a_third_storage_setting()
    {
        // The README's `[OPEN]` 6 is settled as TWO storage settings and no third: one account name
        // holding the FS-16 §8.2 table and the §6 containers together, one emulator string serving
        // both clients locally, and the §6 blob endpoint COMPOSED from the name rather than
        // configured beside it. Nothing held the "no third" half. The two roster tests above pass
        // just as happily with a third storage key in code and a row for it in the README, and
        // JobStorageRegistrationTests proves what the endpoint IS composed from without proving
        // that nothing else may name it — so an endpoint setting could return and leave §4, §6 and
        // §8.2 free to address different accounts again, which is the failure the composition
        // exists to make unreachable.
        //
        // Read off disk rather than off the roster above, because that roster is hand-maintained: a
        // key the service read and nobody added to it would be invisible in both directions. The
        // prose form this lane writes for the namespace itself carries no letter after its last
        // underscore and is therefore not a name — see the pattern.
        List<string> named = [];

        foreach (string file in LaneSourceAndDocFiles())
        {
            foreach (Match match in StorageSettingName().Matches(File.ReadAllText(file)))
            {
                named.Add(match.Value);
            }
        }

        named.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ShouldBe(
            [PlaygroundSettings.StorageAccountKey, PlaygroundSettings.StorageEmulatorKey],
            Case.Sensitive,
            "the storage contract is two settings and no third — the blob endpoint is a projection "
            + "of the account name, not a setting of its own (README `[OPEN]` 6)");
    }

    [Fact]
    public void The_matcher_skips_the_sibling_deployables_and_still_reads_the_services_own_Jobs()
    {
        // Two halves of one decision, and until this test neither of them was pinned. The caller
        // above enumerates the lane and forbids a third storage setting anywhere in it, and the
        // enumeration narrows that to the service: a sibling deployable under the lane's jobs/ root
        // answers to a README and a suite of its own. What the narrowing gives up — the same
        // no-third property over the job tree — is RE-469's, not claimed away here. The skip is
        // anchored to the FIRST path segment because the service has a Jobs/ source folder of its
        // own carrying the job-status code, and an enumeration rewritten to test the segment
        // anywhere would keep every assertion above green while blinding the caller to exactly the
        // files it most needs to read. That is a hole no other assertion in this class reports, so
        // both halves are asserted here rather than left to the enumeration's remarks.
        //
        // Deliberately no setting name anywhere in this test: the caller reads this file too.
        string[] read =
        [
            .. LaneSourceAndDocFiles()
                .Select(file => Path.GetRelativePath(LaneFiles.LaneRoot, file)),
        ];

        read.Where(file => file.StartsWith(
                Path.Combine("src", "Rendlio.Playground.Api", "Jobs") + Path.DirectorySeparatorChar,
                StringComparison.Ordinal))
            .ShouldNotBeEmpty("the service's own Jobs/ folder is the service, and is read");

        read.Where(file => file.StartsWith(
                "jobs" + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            .ShouldBeEmpty("a deployable under jobs/ answers to its own README and its own suite");
    }

    [Fact]
    public void The_readme_lists_every_error_code_the_conversion_ladder_can_return()
    {
        // FS-17 §6 maps each of these to a sentence the visitor reads and B1 mocks them from the FS
        // text, so a code returned and not documented is a client branch nobody can write.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        string[] codes =
        [
            Errors.ApiErrors.FileTooLarge,
            Errors.ApiErrors.RateLimited,
            Errors.ApiErrors.MissingField,
            Errors.ApiErrors.TurnstileFailed,
            Errors.ApiErrors.UnsupportedType,
            Errors.ApiErrors.EncryptedFile,
            Errors.ApiErrors.BadOptions,
        ];

        foreach (string code in codes)
        {
            readme.ShouldContain("`" + code + "`", Case.Sensitive);
        }
    }

    [Fact]
    public void The_readme_carries_the_FS_16_section_9_metric_names_and_every_reason_label()
    {
        // The names and the labels are the contract the OTLP exporter and the ops dashboards are
        // written against, and this README is where an operator reads them.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain(PlaygroundMetricNames.UploadsTotal, Case.Sensitive);
        readme.ShouldContain(PlaygroundMetricNames.UploadRejectedTotal, Case.Sensitive);

        foreach (string reason in UploadRejectionReasons.All)
        {
            readme.ShouldContain(reason, Case.Sensitive);
        }

        foreach (string outcome in UploadOutcomes.All)
        {
            readme.ShouldContain(outcome, Case.Sensitive);
        }
    }

    [Fact]
    public void The_readmes_queue_message_is_the_message_the_service_enqueues()
    {
        // The §4 message is a contract with a consumer written from the same FS text, and this block
        // is where a reader of this repository learns its shape. A member renamed in the producer
        // without renaming it here would leave two contracts.
        JsonElement documented = ReadmeJsonBlockContaining("\"schemaVersion\"").RootElement;

        documented.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["schemaVersion", "jobId", "mode", "inputBlob", "options", "enqueuedUtc"]);

        documented.GetProperty("schemaVersion").GetInt32()
            .ShouldBe(Conversions.ConvertJobMessage.CurrentSchemaVersion);
        documented.GetProperty("mode").GetString().ShouldBe(Conversions.ConvertJobMessage.ConvertMode);

        documented.GetProperty("options").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["pdfa", "email", "marketingOptIn", "corpusOptIn"]);

        // The documented default is the one the parser produces for an absent `options` field —
        // including the URS COR-03 consent, which must never be documented as true.
        documented.GetProperty("options").GetProperty("corpusOptIn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void The_readmes_upload_cap_is_the_one_the_service_enforces()
    {
        // A number in two places: the README's ladder table and the reader's constant.
        LaneFiles.ReadText(LaneFiles.ReadmeRelativePath)
            .ShouldContain("10 485 760", Case.Sensitive);

        Conversions.UploadForm.MaxRequestBytes.ShouldBe(10_485_760);
    }

    [Fact]
    public void The_readmes_kill_switch_body_is_the_body_the_service_returns()
    {
        JsonElement documented = ReadmeJsonBlockContaining("\"killSwitch\"").RootElement;

        documented.GetProperty("killSwitch").GetBoolean().ShouldBeTrue();
        documented.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(Errors.ApiErrors.TemporarilyDisabled);
        documented.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["error", "killSwitch"]);
    }

    [Fact]
    public void The_readmes_gallery_body_has_the_six_fields_the_service_serves()
    {
        JsonElement documented = ReadmeJsonBlockContaining("\"samples\"").RootElement;

        JsonElement sample = documented.GetProperty("samples").EnumerateArray().First();
        sample.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["id", "title", "description", "thumbnailUrl", "resultUrl", "reportUrl"]);
    }

    [Fact]
    public void The_readmes_job_status_body_has_the_members_the_service_serves()
    {
        // The README's block is what somebody reads to learn the shape of a done response, and B1
        // mocks that shape from the same FS text (FS-17 Open decision 1). A member renamed here
        // without renaming it there would leave two contracts.
        //
        // Matched on "thumbnails" and not on "resultUrl": the gallery block above it carries a
        // resultUrl too, and would be found first.
        JsonElement documented = ReadmeJsonBlockContaining("\"thumbnails\"").RootElement;

        documented.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "resultUrl", "reportUrl", "thumbnails"]);
        documented.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
    }

    [Fact]
    public void The_readme_lists_every_job_status_the_service_can_return()
    {
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        foreach (string status in JobStatusWire.All)
        {
            readme.ShouldContain("`" + status + "`", Case.Sensitive);
        }
    }

    [Fact]
    public void The_readme_lists_every_job_failure_code_the_service_can_return()
    {
        // The four codes are the contract clients switch on. A code documented and not returned —
        // or returned and not documented — is a client branch nobody can write.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        foreach (string code in JobErrorCodes.All)
        {
            readme.ShouldContain("`" + code + "`", Case.Sensitive);
        }
    }

    [Fact]
    public void The_readmes_status_json_contract_matches_what_the_service_reads()
    {
        // The status.json table is this API's half of an FS-16 [OPEN] and is what the worker's own
        // work item writes against. The bound in particular is a number in two places.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain("`status.json`", Case.Sensitive);
        readme.ShouldContain("`mode`", Case.Sensitive);
        readme.ShouldContain("`errorCode`", Case.Sensitive);
        readme.ShouldContain(
            "`0`.." + $"`{JobStatusDocument.MaxThumbnails}`",
            Case.Sensitive);
    }

    [Fact]
    public void The_readme_says_what_an_operator_sees_when_a_worker_drifts()
    {
        // The errorCode row is the one place the status.json contract says a value is REWRITTEN
        // rather than refused, and what makes that defensible is that an operator sees it. A README
        // documenting the rewrite without the signal would be documenting half the argument.
        //
        // The two words are read out of the code rather than typed here, so renaming either one
        // fails this test instead of leaving the README describing a log nobody writes.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain(
            "`" + JobErrorCodes.DescribeDrift("a sentence, not a code") + "`",
            Case.Sensitive);
        readme.ShouldContain("`" + JobErrorCodes.DescribeDrift(null) + "`", Case.Sensitive);

        // And the bound, which is a number in two places — the same reason the thumbnail bound is
        // pinned above.
        readme.ShouldContain(
            $"{JobErrorCodes.MaxLoggableLength} characters",
            Case.Sensitive);
    }

    [Fact]
    public void The_readmes_sas_lifetime_is_the_one_the_service_mints()
    {
        // FS-16 §3.2 fixes it at an hour and FAMILY-CONTRACTS repeats it to the visitor as a
        // promise, so the README saying anything else would be the promise drifting.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        JobStatusResolver.SasLifetime.ShouldBe(TimeSpan.FromHours(1));
        readme.ShouldContain("**One hour**", Case.Sensitive);
        readme.ShouldContain("1h TTL by design", Case.Sensitive);
    }

    [Fact]
    public void The_readme_documents_both_post_routes_the_service_actually_maps()
    {
        // Verb and path together, read out of the code. The route table at the top of the README is
        // where a reader learns what this service answers, and §3.4's ladder went from "steps 1 and
        // 3" to complete without its path moving — so nothing else in this suite would notice that
        // table going stale.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain(
            "`POST " + Endpoints.PlaygroundEndpoints.ConversionsPath + "`", Case.Sensitive);
        readme.ShouldContain(
            "`POST " + Endpoints.PlaygroundEndpoints.DiagnosePath + "`", Case.Sensitive);
    }

    [Fact]
    public void The_readme_documents_the_FS_16_section_4_mode_the_diagnose_ladder_writes()
    {
        // `convert` is pinned as a JSON value by the queue-message block above. §3.4's mode never
        // appears in a block — there is one canonical §4 example, and a second would be a second
        // thing to keep true — so it is documented in prose, and this is what ties that prose to the
        // producer's constant. The discriminator is the whole of how the worker tells the two
        // pipelines apart, so a README spelling it differently would be a README the worker's author
        // could be misled by.
        LaneFiles.ReadText(LaneFiles.ReadmeRelativePath).ShouldContain(
            "`mode: \"" + Conversions.ConvertJobMessage.DiagnoseMode + "\"`", Case.Sensitive);
    }

    [Fact]
    public void The_readme_documents_the_one_refusal_the_two_ladders_do_not_share()
    {
        // §3.4's `options.pdfa` rule is the only thing about this API a client has to branch on per
        // route, and its reading is an [OPEN] — `pdfa: false` is accepted — so the README has to
        // carry BOTH halves or a B1 client would be mocked from half a rule. The code is pinned by
        // ConversionOptionsTests; this is the prose.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain("`options.pdfa`", Case.Sensitive);
        readme.ShouldContain("`pdfa: false`", Case.Sensitive);
        readme.ShouldContain("`" + Errors.ApiErrors.BadOptions + "`", Case.Sensitive);
    }

    [Fact]
    public void The_readme_documents_the_status_route_the_service_actually_maps()
    {
        // Verb and path together: the README's route table is where a reader learns both, and §3.4
        // makes "the same GET" the whole reason there is one route rather than two.
        LaneFiles.ReadText(LaneFiles.ReadmeRelativePath)
            .ShouldContain("`GET " + Endpoints.JobStatusEndpoint.Path + "`", Case.Sensitive);
    }

    [Fact]
    public void The_readme_names_the_one_hosted_api_base()
    {
        // Suite rule: api.rendlio.com is the ONE hosted-API base, and bare URLs belong to the
        // flagship. A README that documented a per-product host would be documenting a second base.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain("https://api.rendlio.com", Case.Sensitive);
        readme.ShouldNotContain("api-playground.", Case.Insensitive);
        readme.ShouldNotContain("playground.rendlio.com", Case.Insensitive);
    }

    [Fact]
    public void The_readmes_gallery_example_is_a_sample_the_service_actually_serves()
    {
        // The member NAMES are pinned above; these are the VALUES. The README's block is what
        // somebody copies to see what a caller receives, and it hard-codes both a sample id and
        // three absolute URLs built from the default PLAY_SAMPLES_BASE_URL — so a renamed id or a
        // changed default would leave the copy-pasteable example describing a response nobody gets.
        // B2-17 regenerates the document; this is what makes it regenerate the README with it.
        JsonElement documented = ReadmeJsonBlockContaining("\"samples\"").RootElement
            .GetProperty("samples").EnumerateArray().First();

        SampleGalleryResponse served = SampleGallery.Load(new Uri(PlaygroundSettings.DefaultSamplesBaseUrl));

        string id = documented.GetProperty("id").GetString().ShouldNotBeNull();
        GallerySample? sample = served.Samples.SingleOrDefault(candidate => candidate.Id == id);

        sample.ShouldNotBeNull($"the README documents the sample '{id}', which the gallery does not serve");
        sample.Title.ShouldBe(documented.GetProperty("title").GetString());
        sample.ThumbnailUrl.ShouldBe(documented.GetProperty("thumbnailUrl").GetString());
        sample.ResultUrl.ShouldBe(documented.GetProperty("resultUrl").GetString());
        sample.ReportUrl.ShouldBe(documented.GetProperty("reportUrl").GetString());

        // The description is abridged in the README, so it is not compared — but it must carry the
        // same marker, or the README would be presenting placeholder metadata as real output.
        documented.GetProperty("description").GetString().ShouldNotBeNull()
            .ShouldContain("PLACEHOLDER", Case.Sensitive);
    }

    /// <summary>
    /// The first fenced <c>json</c> block in the README whose body contains
    /// <paramref name="marker"/>, parsed.
    /// </summary>
    private static JsonDocument ReadmeJsonBlockContaining(string marker)
    {
        string[] lines = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath).Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("```json", StringComparison.Ordinal))
            {
                continue;
            }

            int end = Array.FindIndex(lines, i + 1, line => line.StartsWith("```", StringComparison.Ordinal));
            Assert.True(end > i, "an unterminated ```json block in " + LaneFiles.ReadmeRelativePath);

            string body = string.Join('\n', lines[(i + 1)..end]);
            if (body.Contains(marker, StringComparison.Ordinal))
            {
                return JsonDocument.Parse(body);
            }

            i = end;
        }

        Assert.Fail($"no ```json block in {LaneFiles.ReadmeRelativePath} contains {marker}");
        return JsonDocument.Parse("{}");
    }

    /// <summary>
    /// Every committed <c>.cs</c> and <c>.md</c> file of the <em>service</em>, build output and the
    /// sibling deployables under <c>jobs/</c> excluded.
    /// </summary>
    /// <returns>Absolute paths.</returns>
    /// <remarks>
    /// <para>Source and prose together, and no exemptions within the service: a setting named only
    /// in a test fixture or only in a README row is still a setting somebody will reach for.</para>
    /// <para><c>jobs/</c> is excluded because what lives under it is a separate deployable with its
    /// own settings contract and its own README, not part of the service's. B2-12's FS-16 §6
    /// retention job reads a third storage key of its own — a full connection string for local
    /// development, which the service deliberately does not have. (Its name is not spelled anywhere
    /// in this file: this file is itself a <c>.cs</c> under the lane, so the caller's matcher reads
    /// these very remarks, and naming it here would reintroduce exactly the name the exclusion
    /// removes.) The exclusion says whose settings contract this class asserts; it is not a claim
    /// that the extra key is harmless. What makes it safe is narrow and does not generalise: that
    /// key is development-only and mutually exclusive with the shared account name — both set
    /// fails the job's start-up rather than picking one — and the deployed account runs
    /// <c>allowSharedKeyAccess: false</c>, so there is no key to put in it. It is the job's
    /// analogue of the service's own emulator string, not an endpoint configured beside the
    /// account, so §4 / §6 / §8.2 still cannot come to address different accounts. Read it no
    /// wider than that. The job does <em>not</em> address storage of its own: it resolves the
    /// deployed account from the same account setting the service reads, and sweeps the service's
    /// own §6 containers. So a later deployable under <c>jobs/</c> that did configure a divergent
    /// endpoint would not be blessed by this exclusion so much as unseen by it — and that is the
    /// cost. It is a real one, and tracked (RE-469) rather than argued away: with these files
    /// unenumerated, nothing holds the job tree to the no-third property.
    /// <c>Rendlio.Playground.Cleanup.Tests.JobDocumentationTests</c> does pair the job's settings
    /// with its own README in both directions, as the two roster tests above do for the service —
    /// but that is the roster half only, and it passes with the third key present, so it does not
    /// stand in for what is given up. The lane's credential scan is deliberately NOT scoped this
    /// way and still reads the job.</para>
    /// <para>The exclusion is anchored to the <em>first</em> segment on purpose. The service has a
    /// <c>Jobs/</c> source folder of its own (<c>src/Rendlio.Playground.Api/Jobs</c>) holding the
    /// job-status code, and matching the segment anywhere would drop exactly the files this caller
    /// most needs to read.</para>
    /// </remarks>
    private static IEnumerable<string> LaneSourceAndDocFiles() =>
        Directory
            .EnumerateFiles(LaneFiles.LaneRoot, "*", SearchOption.AllDirectories)
            .Where(file =>
                file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select(file => Path
                .GetRelativePath(LaneFiles.LaneRoot, file)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            .Where(segments =>
                !segments.Any(segment =>
                    segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
                    || segment.Equals("obj", StringComparison.OrdinalIgnoreCase))
                && !segments[0].Equals("jobs", StringComparison.OrdinalIgnoreCase))
            .Select(segments => Path.Combine(LaneFiles.LaneRoot, Path.Combine(segments)));

    /// <summary>
    /// A storage setting's full name: the shared prefix, then at least one upper-case run.
    /// </summary>
    /// <returns>The matcher.</returns>
    /// <remarks>
    /// The trailing run is what makes this a name matcher rather than a prefix matcher, so the
    /// wildcard form the lane writes for the namespace itself — the prefix and an asterisk — is not
    /// a match, and neither is the pattern text in this file.
    /// </remarks>
    [GeneratedRegex("PLAY_STORAGE_[A-Z]+(?:_[A-Z]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex StorageSettingName();
}
