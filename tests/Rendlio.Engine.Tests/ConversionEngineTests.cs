using System.Reflection;
using Rendlio.Layout;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The orchestrator's entry point: what it wraps around the FS-00 §3 stages, and what a caller
/// therefore does not have to remember. <c>OutputProtocolTests</c> already holds the FS-12 §10
/// protocol itself, so these tests assert the composition — that the governor is built from the
/// request and disposed, that the scope is committed by the protocol and not by the pipeline, that
/// the FS-09 §2 envelope is assembled once from the build stamp and the canonical options, and that
/// the host's cancellation reaches the run.
/// </summary>
public sealed class ConversionEngineTests
{
    private static readonly InputInfo Input = new(OutputFixtures.Sha256, 183422, "invoice.xlsx");

    [Fact]
    public void The_documents_a_pipeline_writes_are_promoted_by_the_protocol()
    {
        using var directory = new OutputDirectory();
        string document = directory.PathTo("invoice.pdf");
        CompatibilityReport? emitted = null;

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(),
            (context, outputs) =>
            {
                outputs.Write(document, OutputFixtures.Document("pdf"));
                return context.Envelope with { PageCount = 7 };
            },
            report => emitted = report);

        outcome.Outputs.ShouldBe([document]);
        outcome.ExitCode.ShouldBe(ReportStatus.Success.ToExitCode());
        directory.FileNames().ShouldBe(["invoice.pdf"]);
        emitted.ShouldNotBeNull();
        emitted.PageCount.ShouldBe(7);
    }

    [Fact]
    public void A_failing_pipeline_leaves_no_document_and_the_report_is_still_emitted()
    {
        using var directory = new OutputDirectory();
        CompatibilityReport? emitted = null;

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(),
            (_, outputs) =>
            {
                outputs.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("half"));
                throw new InvalidOperationException("stage defect");
            },
            report => emitted = report);

        // FS-12 §10.3 and §10.4 together: nothing survives on disk, and the report exists anyway.
        directory.FileNames().ShouldBeEmpty();
        outcome.Outputs.ShouldBeEmpty();
        outcome.Failure.ShouldBeOfType<InvalidOperationException>();
        outcome.ExitCode.ShouldBe(ReportStatus.Error.ToExitCode());
        emitted.ShouldNotBeNull();
        emitted.Result.Status.ShouldBe(ReportStatus.Error);
    }

    [Fact]
    public void The_pipeline_receives_a_governor_built_from_the_requests_limits()
    {
        ResourceLimits limits = ResourceLimits.Defaults with
        {
            Timeout = TimeSpan.FromSeconds(42),
            MaxMemoryBytes = 4096,
        };
        ResourceLimits? seen = null;

        ConversionEngine.Convert(
            Request() with { Limits = limits },
            (context, _) =>
            {
                seen = context.Governor.Limits;
                return context.Envelope;
            },
            static _ => { });

        seen.ShouldBe(limits);
    }

    [Fact]
    public void The_governor_observes_the_host_token()
    {
        using var host = new CancellationTokenSource();
        bool observed = false;

        ConversionEngine.Convert(
            Request(),
            (context, _) =>
            {
                host.Cancel();
                observed = context.Governor.Token.IsCancellationRequested;
                return context.Envelope;
            },
            static _ => { },
            host.Token);

        observed.ShouldBeTrue(
            "the governor's linked token has to carry the host's cancellation, or FS-12 §9's stop "
            + "request never reaches a stage.");
    }

    [Fact]
    public void A_host_that_cancels_ends_the_run_as_a_resource_limit()
    {
        using var host = new CancellationTokenSource();
        using var directory = new OutputDirectory();
        CompatibilityReport? emitted = null;

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(),
            (context, outputs) =>
            {
                outputs.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("half"));
                host.Cancel();
                context.Governor.Token.ThrowIfCancellationRequested();
                return context.Envelope;
            },
            report => emitted = report,
            host.Token);

        // FS-12 §9: an interrupt is a request to stop, and the run unwinds through §10 — temp
        // outputs deleted, report written, exit 4.
        outcome.ExitCode.ShouldBe(ReportStatus.ResourceLimit.ToExitCode());
        directory.FileNames().ShouldBeEmpty();
        emitted.ShouldNotBeNull();
        emitted.Warnings.Select(static warning => warning.Code)
            .ShouldContain(SecurityWarnings.Cancelled);
    }

    [Fact]
    public void A_host_token_that_is_already_cancelled_stops_the_run_at_its_first_checkpoint()
    {
        // The entry-time half of FS-12 §9. The two tests above trip the token while the pipeline is
        // running; a host that hands in a token that is *already* cancelled — a sidecar shutting
        // down, a queued job cancelled before it was picked up — reaches the governor's constructor
        // rather than its watchdog, and a linked source built from an already-cancelled token is
        // the easy thing to get wrong. Nothing else here drives that path.
        using var host = new CancellationTokenSource();
        host.Cancel();
        using var directory = new OutputDirectory();
        CompatibilityReport? emitted = null;
        bool worked = false;

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(),
            (context, outputs) =>
            {
                // What FS-12 §6 item 1 has every stage do on entry, and the whole of how a stop
                // request reaches work that has already started.
                context.Governor.Checkpoint(PipelineStage.Parse);

                worked = true;
                outputs.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("pdf"));
                return context.Envelope;
            },
            report => emitted = report,
            host.Token);

        worked.ShouldBeFalse("the first checkpoint has to throw, or the run does its work anyway.");
        outcome.ExitCode.ShouldBe(ReportStatus.ResourceLimit.ToExitCode());
        outcome.Outputs.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();
        emitted.ShouldNotBeNull();
        emitted.Warnings.Select(static warning => warning.Code).ShouldContain(SecurityWarnings.Cancelled);
    }

    [Fact]
    public void The_envelope_carries_the_build_stamp_the_input_and_the_canonical_options()
    {
        var options = new ConvertOptions { Format = OutputFormat.PdfA, Deterministic = true };
        CompatibilityReport? emitted = null;

        ConversionEngine.Convert(
            Request() with { Options = options },
            static (context, _) => context.Envelope,
            report => emitted = report);

        emitted.ShouldNotBeNull();
        emitted.Engine.ShouldBe(RendlioBuild.Engine);
        emitted.Engine.ReleaseDate.ShouldBe(RendlioBuild.ReleaseDate);
        emitted.Input.ShouldBe(Input);
        emitted.Mode.ShouldBe(ReportMode.Convert);

        // The same object CanonicalOptions produces, not a second assembly of it: FS-09 §2's echo
        // and FS-07 §8.2's hash input have to be one value (FS-10 §7.1).
        emitted.Options.ToJsonString()
            .ShouldBe(CanonicalOptions.From(options, ResourceLimits.Defaults).ToJsonString());
    }

    [Fact]
    public void A_diagnose_request_reports_the_diagnose_mode()
    {
        CompatibilityReport? emitted = null;

        ConversionEngine.Convert(
            Request() with { Mode = ReportMode.Diagnose },
            static (context, _) => context.Envelope,
            report => emitted = report);

        emitted.ShouldNotBeNull();
        emitted.Mode.ShouldBe(ReportMode.Diagnose);
    }

    [Fact]
    public void The_report_is_emitted_exactly_once()
    {
        int emissions = 0;

        ConversionEngine.Convert(
            Request(),
            static (context, _) => context.Envelope,
            _ => emissions++);

        emissions.ShouldBe(1);
    }

    [Fact]
    public void The_accumulator_the_pipeline_records_into_is_the_one_that_is_sealed()
    {
        CompatibilityReport? emitted = null;

        ConversionEngine.Convert(
            Request(),
            static (context, _) =>
            {
                context.Report.Warn(SecurityWarnings.Cancelled, WarningSeverity.Info, []);
                return context.Envelope;
            },
            report => emitted = report);

        emitted.ShouldNotBeNull();
        emitted.Warnings.Select(static warning => warning.Code).ShouldBe([SecurityWarnings.Cancelled]);
    }

    [Fact]
    public void The_composed_message_table_knows_the_codes_a_failure_can_raise()
    {
        // FS-12 §10.4 is unconditional and ReportBuilder.Warn throws on a code its table cannot
        // spell, so the table the entry point composes has to know every FS-12 code the protocol can
        // reach. The other modules' ranges are asserted with it because a builder is composed once
        // for the whole run, not per stage.
        foreach (string code in
            new[] { SecurityWarnings.Cancelled, SecurityWarnings.TimeoutExceeded, SecurityWarnings.MemoryCapExceeded })
        {
            EngineWarnings.Messages.Contains(code).ShouldBeTrue(code);
        }

        // And FS-03's range, which is the sharp end of the same rule the other way round: a module
        // that gains a table and does not join the expression compiles, and every test of it in
        // isolation stays green, because its own suite builds a builder over its own table. What
        // fails is the first Warn on a run that reached that stage — the one place FS-12 §10.4 does
        // not allow a warning to be lost. These are the two codes FS-03 §4 raises.
        foreach (string code in
            new[] { LayoutWarnings.InvalidPrintArea, LayoutWarnings.SheetHasNoPrintableContent })
        {
            EngineWarnings.Messages.Contains(code).ShouldBeTrue(code);
        }

        EngineWarnings.Messages.Contains("W0000").ShouldBeFalse(
            "a table that answered yes to everything would make the assertions above vacuous.");
    }

    [Fact]
    public void Every_warning_code_a_module_declares_is_one_the_composed_table_can_spell()
    {
        // EngineWarnings' own remarks state the rule — a module that gains a table joins that
        // expression in the same change — and until this test nothing enforced it. It has now been
        // missed twice: FS-03's table, and FS-04's W25xx, which shipped complete and was composed
        // only into a test helper of its own (Rendlio.Layout.Tests.CfRun). Both compiled, and both
        // left every module's own suite green, because a module's tests build a ReportBuilder over
        // that module's own table. What fails is the first Warn on a run that reached the stage —
        // the one place FS-12 §10.4 does not allow a warning to be lost. The test above pins the
        // codes two named modules raise; this one censuses the modules instead, so a table added
        // tomorrow and left out fails on the day it is added rather than the day it first warns.
        //
        // The sweep is over the module assemblies beside the test binary — exactly the set
        // Rendlio.Engine references — and over `public const string` fields shaped like a code,
        // which is how every module in the tree declares one. Keying on the constants rather than
        // on the tables is deliberate: FS-02 declares its codes in Rendlio.NumberFormats while
        // NumberFormatMessages builds its table in Rendlio.Ooxml, so a census of table-owning
        // types alone would skip that range without saying so.
        var declared = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var swept = new List<string>();
        string self = typeof(ConversionEngineTests).Assembly.GetName().Name ?? string.Empty;

        foreach (string path in Directory
            .EnumerateFiles(AppContext.BaseDirectory, "Rendlio.*.dll")
            .OrderBy(static path => path, StringComparer.Ordinal))
        {
            var module = Assembly.LoadFrom(path);
            string name = module.GetName().Name ?? string.Empty;

            if (string.Equals(name, self, StringComparison.Ordinal))
            {
                continue;
            }

            swept.Add(name);

            foreach (Type type in module.GetExportedTypes())
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (!field.IsLiteral
                        || field.FieldType != typeof(string)
                        || field.GetRawConstantValue() is not string code
                        || !WarningMessageTable.CodePattern().IsMatch(code))
                    {
                        continue;
                    }

                    declared[code] = $"{name}.{type.Name}.{field.Name}";
                }
            }
        }

        // A sweep that reached nothing would satisfy the census below having asserted nothing, so
        // the modules that publish a range today are named, and the count is floored.
        foreach (string module in
            new[] { "Rendlio.Layout", "Rendlio.NumberFormats", "Rendlio.Ooxml", "Rendlio.Recalc", "Rendlio.Text" })
        {
            swept.ShouldContain(module);
        }

        declared.Count.ShouldBeGreaterThan(100, "the modules together declare well over a hundred codes.");

        string[] unspellable =
        [
            .. declared
                .Where(static entry => !EngineWarnings.Messages.Contains(entry.Key))
                .Select(static entry => $"{entry.Key} ({entry.Value})"),
        ];

        unspellable.ShouldBeEmpty(
            "every code a module declares has to be one the run's composed table can spell, or the "
            + "first Warn reaching it throws instead of recording: " + string.Join(", ", unspellable));
    }

    [Fact]
    public void The_console_entry_hands_the_pipeline_a_live_host_token()
    {
        CancellationToken seen = default;

        ConversionEngine.ConvertFromConsole(
            Request(),
            (context, _) =>
            {
                seen = context.Governor.Token;
                return context.Envelope;
            },
            static _ => { });

        // Not CancellationToken.None: the console entry exists to install FS-12 §9's handler, and a
        // run whose token could never be tripped has none installed.
        seen.CanBeCanceled.ShouldBeTrue();
        seen.IsCancellationRequested.ShouldBeFalse();
    }

    [Fact]
    public void The_governor_is_disposed_when_the_run_ends()
    {
        // The entry point's own docs give this as one of the four mistakes it exists to make
        // unrepeatable — "a governor not disposed leaves a timer armed". Measured rather than
        // assumed: deleting the `using` outright is caught by the BUILD (CA2000 is an error here),
        // so what these two add is the observable end state — the governor a run handed its
        // pipeline is dead when the run returns, on the success path and on the failing one. A
        // dispose moved out of the `using` to the last line of the method satisfies both, because
        // OutputProtocol.Run does not rethrow; that shape leaks only on a throw before the
        // protocol starts, and nothing can observe it from out here.
        ResourceGovernor? governor = null;

        ConversionEngine.Convert(
            Request(),
            (context, _) =>
            {
                governor = context.Governor;
                return context.Envelope;
            },
            static _ => { });

        governor.ShouldNotBeNull();
        Should.Throw<ObjectDisposedException>(
            () => _ = governor.Token,
            "the governor the pipeline was handed is still usable after the run, so Convert did "
            + "not dispose it: its watchdog timer and its linked token source are still alive.");
    }

    [Fact]
    public void The_governor_is_disposed_when_the_pipeline_throws()
    {
        // The path a `using` exists for. FS-12 §10.3 unwinds a failed run through the protocol, and
        // a governor released only on the success path is a leak on exactly the runs a host is most
        // likely to repeat.
        ResourceGovernor? governor = null;

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(),
            (context, _) =>
            {
                governor = context.Governor;
                throw new InvalidOperationException("stage defect");
            },
            static _ => { });

        outcome.Failure.ShouldBeOfType<InvalidOperationException>();
        governor.ShouldNotBeNull();
        Should.Throw<ObjectDisposedException>(() => _ = governor.Token);
    }

    [Fact]
    public void The_console_entry_refuses_null_arguments_too()
    {
        // It installs FS-12 §9's handler before it validates anything, so the guards are worth
        // asserting on this door as well as on Convert's: a null that got past here would leave a
        // console handler behind on the way out.
        Should.Throw<ArgumentNullException>(() => ConversionEngine.ConvertFromConsole(
            null!,
            static (context, _) => context.Envelope,
            static _ => { }));

        Should.Throw<ArgumentNullException>(() => ConversionEngine.ConvertFromConsole(
            Request(),
            null!,
            static _ => { }));

        Should.Throw<ArgumentNullException>(() => ConversionEngine.ConvertFromConsole(
            Request(),
            static (context, _) => context.Envelope,
            null!));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => ConversionEngine.Convert(
            null!,
            static (context, _) => context.Envelope,
            static _ => { }));

        Should.Throw<ArgumentNullException>(() => ConversionEngine.Convert(
            Request(),
            null!,
            static _ => { }));

        Should.Throw<ArgumentNullException>(() => ConversionEngine.Convert(
            Request(),
            static (context, _) => context.Envelope,
            null!));
    }

    private static ConversionRequest Request() => new() { Input = Input };
}
