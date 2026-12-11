using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// The contracts a run has to hold that are not FS-13 §2.2 rule 1's retry policy: the bytes a
/// sidecar is written as, that two runs over the same inputs write the same ones, the ambient
/// culture, and what the runner does with an argument or an exception it was not expecting.
/// </summary>
/// <remarks>
/// <para><strong>Why the bytes and not just the record.</strong> §2.4 step 3 runs the differential
/// pipeline oracle-vs-oracle over two whole trees, and step 4 has a human read the result. A sidecar
/// whose bytes depended on the host — a BOM, a CRLF, a separator from the operator's locale — would
/// report every file in the corpus as changed and bury the handful that really did. That is
/// <c>docs/DEVELOPMENT.md</c> §6 checklist row 6's class, one layer out.</para>
/// <para><strong>Why the exception.</strong> FS-13 §4.2 fixes three exit codes and this project's
/// README documents them; a fourth — an unhandled exception's — would be a code no caller has a
/// meaning for, discovered on the rig, mid-session. The production edge does not throw
/// (<c>ComApartment.TryRun</c> turns everything into an <see cref="ExportAttempt"/>), so this pins
/// the backstop rather than a live path.</para>
/// </remarks>
public sealed class OracleRunnerContractTests : IDisposable
{
    private const string Id = "PUB-0001";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "orc-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

    [Fact]
    public void The_HRN001_timeout_text_states_its_budget_with_an_invariant_decimal_point()
    {
        // {comError} is the operator's whole account of a file that did not export, read off a log
        // written on the rig by someone who need not share the reader's locale. The budget is the
        // one number in it.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut, ScriptedAttempt.TimedOut);

        ExportRunResult result = InHostileCulture(() => ExportRun.Execute(
            [Item(Id)],
            rig,
            TestRepo.Baseline,
            Clock,
            TimeSpan.FromSeconds(1.5)));

        string line = result.Diagnostics.ShouldHaveSingleItem().Line;
        line.ShouldContain("timed out twice, 1.5 s each");
        line.ShouldNotContain("1,5");
    }

    [Fact]
    public void The_texts_a_lost_rig_adds_state_the_budget_with_an_invariant_decimal_point_too()
    {
        // The same reader and two new sentences that carry the budget: the reason a run stopped,
        // which `harness battery --aggregate` repeats when it refuses the run, and the HRN001 of a
        // file whose fresh instance hung after the first one died.
        using var stopped = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut) { RestartsBeforeFailure = 0 };
        using var lost = new FakeRig(TestRepo.State, ScriptedAttempt.RigLost, ScriptedAttempt.TimedOut);

        (string? reason, string line) = InHostileCulture(() => (
            ExportRun.Execute([Item(Id)], stopped, TestRepo.Baseline, Clock, TimeSpan.FromSeconds(1.5))
                .Abandoned,
            ExportRun.Execute([Item(Id)], lost, TestRepo.Baseline, Clock, TimeSpan.FromSeconds(1.5))
                .Diagnostics.ShouldHaveSingleItem().Line));

        reason.ShouldNotBeNull().ShouldContain("(timed out after 1.5 s)");
        line.ShouldContain("then timed out after 1.5 s on a fresh instance");
        reason.ShouldNotContain("1,5");
        line.ShouldNotContain("1,5");
    }

    [Fact]
    public void The_sidecar_a_run_writes_is_the_same_bytes_whatever_culture_the_rig_runs_under()
    {
        ExportOnce();
        byte[] invariant = Sidecar();
        Clear();

        InHostileCulture(ExportOnce);

        Sidecar().ShouldBe(invariant);
    }

    [Fact]
    public void Two_runs_over_the_same_workbook_write_the_same_sidecar_bytes()
    {
        // The re-export case §2.4 step 2 creates: the same corpus goes through the rig again, and
        // the only field allowed to move is the timestamp — which is why the clock is injected.
        // Anything else moving would make step 3's oracle-vs-oracle diff unreadable. A forward
        // guard rather than a test the current code can fail: nothing in Record reads the host
        // today, and this is what says it has to stay that way.
        ExportOnce();
        byte[] first = Sidecar();

        ExportOnce();

        Sidecar().ShouldBe(first);
    }

    [Fact]
    public void The_sidecar_on_disk_carries_no_bom_and_no_carriage_return()
    {
        // Asserted on the file rather than on ToJson()'s string, because the encoding is chosen at
        // the write: a UTF8Encoding that emits the identifier is the one-character change that would
        // put three bytes in front of every sidecar in the tree.
        ExportOnce();
        byte[] bytes = Sidecar();

        bytes.Length.ShouldBeGreaterThan(3);
        (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            .ShouldBeFalse("a sidecar carries no UTF-8 BOM");
        Array.IndexOf(bytes, (byte)'\r').ShouldBe(-1, "a sidecar is LF-terminated on both platforms");
        bytes[^1].ShouldBe((byte)'\n');
    }

    [Fact]
    public void A_machine_name_outside_ascii_survives_the_sidecar_round_trip()
    {
        // Environment.MachineName is whatever the operator named the box, and docs/ops/oracle-rig.md
        // §1 registers that name verbatim. Mangling it would break the one field tying an export to
        // a registered rig, and would do it on exactly the machines least like the one this was
        // written on. Green today under every single-token change to the write, because
        // Utf8JsonWriter's default encoder escapes non-ASCII before the bytes are chosen: this holds
        // the round trip across a later change to either the encoder or the encoding, which is where
        // it would actually break.
        const string Machine = "RÍG-ØÎ-日本";
        var state = new RigState(new RigMachineState(
            Machine,
            @"C:\Windows\Fonts",
            TestRepo.State.FontListHash,
            TestRepo.State.ResolvedPaletteHash,
            TestRepo.Regional));
        using var rig = new FakeRig(state, ScriptedAttempt.Exported);

        ExportRun.Execute([Item(Id)], rig, TestRepo.Baseline, Clock, Budget)
            .Exported.ShouldBe([Id]);

        Read().Machine.ShouldBe(Machine);
    }

    [Fact]
    public void The_sidecar_carries_the_two_readings_that_make_it_a_v2()
    {
        // The whole v2 write, at the two argument positions that carry it. Nothing else in this
        // assembly reaches them: every other assertion here compares a sidecar against another
        // sidecar, so passing null for either would leave both sides equal and the suite green,
        // and the rig would then export v1s forever — legal by §2.2 rule 3's amendment, silent by
        // construction, and worth a corpus re-export to discover.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported)
        {
            SheetPages = Sheets,
        };

        ExportRun.Execute([Item(Id)], rig, TestRepo.Baseline, Clock, Budget)
            .Exported.ShouldBe([Id]);

        OracleRecord record = Read();
        record.SheetPages.ShouldBe(Sheets);
        record.Regional.ShouldBe(TestRepo.Regional);
    }

    [Fact]
    public void A_rig_that_could_not_read_its_worksheets_writes_a_v1_the_reader_still_accepts()
    {
        // §2.2 rule 3's amendment makes the degraded shape legal rather than an error, so this is
        // the arm that says what "legal" costs: the member is absent from the bytes — not written
        // as null, not written empty — and TryRead accepts the file.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported) { SheetPages = null };

        ExportRun.Execute([Item(Id)], rig, TestRepo.Baseline, Clock, Budget)
            .Exported.ShouldBe([Id]);

        Encoding.UTF8.GetString(Sidecar())
            .ShouldNotContain(OracleRecord.SheetPagesField, Case.Sensitive);
        Read().SheetPages.ShouldBeNull();
    }

    [Fact]
    public void A_sidecar_that_read_its_worksheets_is_eleven_keys_and_a_degraded_one_is_ten()
    {
        // The only read-out an operator has. A failed per-sheet read is legal under §2.2 rule 3's
        // amendment and writes a file nothing else tells apart from a good one, so
        // docs/ops/oracle-rig.md §7.3 and §7.4 have a re-run of the commissioning smoke count the
        // keys instead: eleven is a runner that read its worksheets, ten is RE-1433's binding fault
        // reported again, and nine is the pre-amendment schema rather than either. Both cardinals
        // are printed there as the signature to look for, and both rest on facts no assertion held
        // until now — that `regional` is written on every export, and that the required fields stay
        // nine. A tenth unconditional key would make a faulted export count eleven and pass the
        // smoke; a `regional` that became conditional would make one count nine and be read as the
        // older schema. Either way the runbook would go quietly false, which is why the numbers are
        // literal here rather than derived from the writer.
        IReadOnlyList<string> healthy = ExportedKeys(Sheets);
        Clear();
        IReadOnlyList<string> degraded = ExportedKeys(null);

        healthy.Count.ShouldBe(11, "a runner whose per-sheet read answered");
        degraded.Count.ShouldBe(10, "the count §7.3 tells an operator is the fault reported again");

        // Which key the difference is, not just how many: a ten that had lost `regional` and kept
        // an empty `sheetPages` would satisfy the counts and invert the runbook's whole diagnosis.
        degraded.ShouldBe(
            [.. healthy.Where(key => !string.Equals(key, OracleRecord.SheetPagesField, StringComparison.Ordinal))],
            ignoreOrder: false);
    }

    [Fact]
    public void The_sidecar_carries_the_reading_of_the_attempt_that_exported_and_not_of_the_one_before()
    {
        // Rule 1's retry, from the sidecar's side. The per-sheet reading belongs to one attempt —
        // FakeRig clears it on entry to Export exactly as ExcelOracleRig does — so a Record that
        // read LastSheetPages anywhere but after the attempt that succeeded would write the timed-out
        // attempt's null here and degrade a good export to a v1.
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut, ScriptedAttempt.Exported)
        {
            SheetPages = Sheets,
        };

        ExportRun.Execute([Item(Id)], rig, TestRepo.Baseline, Clock, Budget)
            .Exported.ShouldBe([Id]);

        rig.Calls.ShouldBe(["export " + Id, "restart", "export " + Id]);
        Read().SheetPages.ShouldBe(Sheets);
    }

    [Fact]
    public void A_null_argument_is_refused_before_a_single_workbook_is_opened()
    {
        using var rig = new FakeRig(TestRepo.State);

        Should.Throw<ArgumentNullException>(() =>
            ExportRun.Execute(null!, rig, TestRepo.Baseline, Clock, Budget));
        Should.Throw<ArgumentNullException>(() =>
            ExportRun.Execute([], null!, TestRepo.Baseline, Clock, Budget));
        Should.Throw<ArgumentNullException>(() =>
            ExportRun.Execute([], rig, null!, Clock, Budget));
        Should.Throw<ArgumentNullException>(() =>
            ExportRun.Execute([], rig, TestRepo.Baseline, null!, Budget));

        rig.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_budget_that_is_not_positive_is_refused_rather_than_run(int seconds)
    {
        // A budget of zero or less hands the apartment a wait that has already expired, so every
        // file in the corpus would time out twice, be killed twice and take HRN001 — a whole rig
        // session, which costs a day, spent proving nothing.
        using var rig = new FakeRig(TestRepo.State);

        Should.Throw<ArgumentOutOfRangeException>(() => ExportRun.Execute(
            [],
            rig,
            TestRepo.Baseline,
            Clock,
            TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void An_exception_escaping_the_rig_is_an_infrastructure_exit_and_not_a_crash()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", Id);

        RunnerRun run = repo.Run(Exploding, clock: null, "export");

        run.ExitCode.ShouldBe(2, "FS-13 §4.2 names three codes and an unhandled exception is not one");
        run.Stderr.ShouldContain("the rig blew up mid-export");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static TimeSpan Budget => PinnedExportSettings.Timeout;

    /// <summary>
    /// What a rig reports for its worksheets: a hidden sheet among visible ones, and three page
    /// counts no other field of the sidecar could be confused with.
    /// </summary>
    private static IReadOnlyList<OracleSheetPages> Sheets =>
    [
        new OracleSheetPages("Summary", Visible: true, Pages: 2),
        new OracleSheetPages("Scratch", Visible: false, Pages: 9),
        new OracleSheetPages("Detail", Visible: true, Pages: 4),
    ];

    private static TimeProvider Clock =>
        new FixedClock(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero));

    private static IOracleRig? Exploding(OracleBaseline pin, out string? failure)
    {
        failure = null;
        return new ExplodingRig();
    }

    /// <summary>
    /// Runs <paramref name="body"/> under a culture that separates time and decimals differently
    /// from the invariant one, then restores the culture.
    /// </summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// <para>A clone of the invariant culture rather than a named one. This project runs under the
    /// repo-wide <c>InvariantGlobalization</c>, where a named culture collapses to the invariant one
    /// and every assertion made under it passes vacuously; a clone needs no ICU data at all, so it
    /// is the same culture here and on the Linux leg. The self-check is what keeps it hostile — the
    /// shape, and the reasoning, are <c>Rendlio.NumberFormats.Tests.HostileCultures</c>'.</para>
    /// <para><see cref="CultureInfo.CurrentCulture"/> is ambient to the execution context, so a
    /// concurrently running test collection is unaffected.</para>
    /// </remarks>
    private static T InHostileCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.DateTimeFormat.TimeSeparator = ".";
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = culture;

            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            new DateTime(2026, 8, 29, 12, 34, 56, DateTimeKind.Utc)
                .ToString("HH:mm:ss", CultureInfo.CurrentCulture)
                .ShouldBe("12.34.56");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary><see cref="InHostileCulture{T}(Func{T})"/> for a body with nothing to return.</summary>
    /// <param name="body">The body.</param>
    private static void InHostileCulture(Action body)
    {
        InHostileCulture(() =>
        {
            body();
            return true;
        });
    }

    private void ExportOnce()
    {
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);

        ExportRun.Execute([Item(Id)], rig, TestRepo.Baseline, Clock, Budget)
            .Exported.ShouldBe([Id]);
    }

    private void Clear() => Directory.Delete(Path.Combine(_root, "tree"), recursive: true);

    private byte[] Sidecar() =>
        File.ReadAllBytes(Path.Combine(_root, "tree", Id + OracleRecord.FileSuffix));

    /// <summary>
    /// Exports one file with the given per-sheet reading and returns the sidecar's top-level keys.
    /// </summary>
    /// <param name="sheets">What the rig reports for its worksheets, or null for a read that failed.</param>
    /// <returns>The keys, in the order they were written.</returns>
    private IReadOnlyList<string> ExportedKeys(IReadOnlyList<OracleSheetPages>? sheets)
    {
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported) { SheetPages = sheets };

        ExportRun.Execute([Item(Id)], rig, TestRepo.Baseline, Clock, Budget)
            .Exported.ShouldBe([Id]);

        using var document = JsonDocument.Parse(Sidecar());
        return [.. document.RootElement.EnumerateObject().Select(property => property.Name)];
    }

    private ExportItem Item(string id)
    {
        string corpus = Path.Combine(_root, "corpus");
        Directory.CreateDirectory(corpus);

        string workbook = Path.Combine(corpus, id + ".xlsx");
        File.WriteAllBytes(workbook, Encoding.UTF8.GetBytes("workbook bytes for " + id));

        return new ExportItem(
            id,
            "public/" + id,
            workbook,
            Path.Combine(_root, "tree", id + OracleRecord.PdfSuffix),
            Path.Combine(_root, "tree", id + OracleRecord.FileSuffix));
    }

    private OracleRecord Read()
    {
        OracleRecord.TryRead(
                File.ReadAllText(Path.Combine(_root, "tree", Id + OracleRecord.FileSuffix)),
                out OracleRecord? record,
                out string? reason)
            .ShouldBeTrue(reason);
        return record!;
    }
}

/// <summary>
/// An <see cref="IOracleRig"/> whose export throws instead of answering.
/// </summary>
/// <remarks>
/// Not a shape the production edge produces — <c>ComApartment.TryRun</c> catches everything and
/// <c>ExcelOracleRig.Export</c> maps it to an <see cref="ExportAttempt"/>. What this pins is what a
/// future edge that forgot to would cost: <c>Program.Run</c>'s catch-all, an exit code FS-13 §4.2
/// actually names, and the exception's text on stderr — instead of a rig session ending in a code
/// nobody has a meaning for.
/// </remarks>
internal sealed class ExplodingRig : IOracleRig
{
    /// <inheritdoc/>
    public RigState State => TestRepo.State;

    /// <inheritdoc/>
    public ExportAttempt Export(string workbookPath, string pdfPath, TimeSpan timeout) =>
        throw new InvalidOperationException("the rig blew up mid-export");

    /// <inheritdoc/>
    public IReadOnlyList<OracleSheetPages>? LastSheetPages => null;

    /// <inheritdoc/>
    public string? Restart() => null;

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
