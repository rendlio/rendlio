using System.Diagnostics;
using Rendlio.Ooxml;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §10 items 1–3 and 5: the fixed temp suffix, the pre-write deletion of a leftover, the
/// all-or-nothing promotion, the top-level cleanup, and the in-memory stdout buffer. The
/// abort fixtures of FS-12 assert this end to end; these assert the primitive that makes it
/// true, so a regression is a failing unit test rather than a truncated PDF in the field.
/// </summary>
/// <remarks>
/// Where a test injects a <see cref="TransientLockRetry"/>, it is asserting that the operation
/// under test goes through §10's retry — the schedule itself is pinned platform-independently in
/// <see cref="TransientLockRetryTests"/>.
/// </remarks>
public sealed class PartialOutputScopeTests
{
    [Fact]
    public void The_partial_suffix_is_the_fixed_string_FS_12_publishes()
    {
        // §10.1: fixed, so a leftover is findable, and so RENDLIO002's ban on clock- and
        // random-derived values (FS-00 §9) cannot be breached by the temp name.
        PartialOutputScope.PartialSuffix.ShouldBe(".rendlio-partial");
    }

    [Fact]
    public void A_temp_path_is_the_output_path_plus_the_suffix_and_never_varies()
    {
        using var directory = new OutputDirectory();
        string output = directory.PathTo("invoice.pdf");

        string first = PartialOutputScope.PartialPathFor(output);
        string second = PartialOutputScope.PartialPathFor(output);

        first.ShouldBe(output + ".rendlio-partial");
        second.ShouldBe(first);
        Path.GetDirectoryName(first).ShouldBe(directory.FullPath);
    }

    [Fact]
    public void A_relative_output_path_resolves_against_the_working_directory()
    {
        // The temp file has to land beside the output on the same volume, or the commit is a
        // copy rather than a rename (§10.2).
        string expected = Path.GetFullPath("invoice.pdf") + PartialOutputScope.PartialSuffix;

        PartialOutputScope.PartialPathFor("invoice.pdf").ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_output_path_is_refused(string path)
    {
        Should.Throw<ArgumentException>(() => PartialOutputScope.PartialPathFor(path));
    }

    [Fact]
    public void An_output_path_may_not_itself_carry_the_partial_suffix()
    {
        // Otherwise one document's final path is another document's leftover, and §10.1's
        // pre-write delete would eat it.
        using var directory = new OutputDirectory();

        Should.Throw<ArgumentException>(
            () => PartialOutputScope.PartialPathFor(directory.PathTo("page-1.png.rendlio-partial")));
    }

    [Fact]
    public void Writing_creates_only_the_temp_file_until_the_commit()
    {
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();

        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));

        directory.FileNames().ShouldBe(["invoice.pdf.rendlio-partial"]);
        scope.IsCommitted.ShouldBeFalse();
        scope.FinalPaths.ShouldBe([directory.PathTo("invoice.pdf")]);
    }

    [Fact]
    public void Committing_renames_the_temp_file_onto_the_final_path()
    {
        using var directory = new OutputDirectory();
        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
            scope.CommitAll();
            scope.IsCommitted.ShouldBeTrue();
        }

        directory.FileNames().ShouldBe(["invoice.pdf"]);
        directory.Read("invoice.pdf").ShouldBe("%PDF-1.7");
    }

    [Fact]
    public void Committing_overwrites_an_existing_output()
    {
        // §10.2 names File.Move with overwrite: a re-run replaces its own previous output.
        using var directory = new OutputDirectory();
        directory.Plant("invoice.pdf", "the previous run");

        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("this run"));
            scope.CommitAll();
        }

        directory.Read("invoice.pdf").ShouldBe("this run");
        directory.FileNames().ShouldBe(["invoice.pdf"]);
    }

    [Fact]
    public void A_destination_another_process_holds_open_is_retried_until_the_rename_is_accepted()
    {
        // The regression this closes. A destination opened without FileShare.Delete — what a
        // real-time scanner does to the file a run has just written, and what a viewer or a sync
        // client does to the previous output — makes MoveFileEx + MOVEFILE_REPLACE_EXISTING
        // return ERROR_ACCESS_DENIED, so the test above failed intermittently with an opaque
        // UnauthorizedAccessException and §10.2's "a re-run replaces its own previous output"
        // was not kept.
        //
        // The handle is released from inside the retry's wait, so the release lands between two
        // attempts with no second thread and no real waiting. Where rename ignores open handles
        // (POSIX), the first attempt already succeeds and nothing is retried; every assertion
        // below holds either way.
        using var directory = new OutputDirectory();
        string output = directory.PathTo("invoice.pdf");
        directory.Plant("invoice.pdf", "the previous run");

        FileStream? scanner = new(output, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            List<TimeSpan> waits = [];
            TransientLockRetry retry = new(
                TransientLockRetry.DefaultRetries,
                TransientLockRetry.DefaultFirstDelay,
                delay =>
                {
                    waits.Add(delay);
                    scanner?.Dispose();
                    scanner = null;
                });

            using (var scope = new PartialOutputScope(null, retry))
            {
                scope.Write(output, OutputFixtures.Document("this run"));
                scope.CommitAll();
                scope.IsCommitted.ShouldBeTrue();
            }

            // One wait where the rename was refused, none where it was not: the lock was ridden
            // out, not waited out to the end of the budget.
            waits.Count.ShouldBeLessThanOrEqualTo(1);
        }
        finally
        {
            scanner?.Dispose();
        }

        directory.Read("invoice.pdf").ShouldBe("this run");
        directory.FileNames().ShouldBe(["invoice.pdf"]);
    }

    [Fact]
    public void A_leftover_temp_file_from_a_crashed_prior_run_is_deleted_before_writing()
    {
        using var directory = new OutputDirectory();
        directory.Plant("invoice.pdf.rendlio-partial", "half a document from the run that crashed");

        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
            scope.CommitAll();
        }

        // Not appended to, not merged with: replaced (§10.1).
        directory.Read("invoice.pdf").ShouldBe("%PDF");
    }

    [Fact]
    public void A_leftover_temp_file_is_gone_even_when_the_write_that_replaced_it_fails()
    {
        using var directory = new OutputDirectory();
        directory.Plant("invoice.pdf.rendlio-partial", "half a document from the run that crashed");

        using (var scope = new PartialOutputScope())
        {
            Should.Throw<InvalidOperationException>(() => scope.Write(
                directory.PathTo("invoice.pdf"),
                static _ => throw new InvalidOperationException("emitter blew up")));
        }

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_leftover_temp_path_that_cannot_be_deleted_is_retried_before_the_write_fails()
    {
        // §10.1's pre-write delete has the same exposure as the commit's rename: the process most
        // likely to be holding a leftover open is the scanner that watched the crashed run write
        // it. A directory standing where the temp file belongs is the permanent version of that
        // refusal and is refused on every platform, which is what makes it a durable pin — the
        // transient version cannot be provoked on demand, which is why this WI exists.
        using var directory = new OutputDirectory();
        directory.PlantDirectory("invoice.pdf.rendlio-partial");

        List<TimeSpan> waits = [];
        using var scope = new PartialOutputScope(null, Retry(waits));

        Exception? refusal = Record.Exception(
            () => scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF")));

        // Windows refuses the delete with UnauthorizedAccessException; POSIX maps EISDIR onto the
        // same type. Asserting the common base keeps the test about the retry rather than about
        // the platform's choice of exception.
        refusal.ShouldNotBeNull();
        refusal.ShouldBeAssignableTo<SystemException>();
        waits.Count.ShouldBe(TransientLockRetry.DefaultRetries);

        // The document never registered, so there is nothing for the commit to promote and
        // nothing for disposal to clean up.
        scope.FinalPaths.ShouldBeEmpty();
    }

    [Fact]
    public void Multi_page_output_promotes_every_page_at_once()
    {
        using var directory = new OutputDirectory();
        using (var scope = new PartialOutputScope())
        {
            foreach (int page in new[] { 1, 2, 3 })
            {
                scope.Write(
                    directory.PathTo($"invoice-{page}.png"),
                    OutputFixtures.Document($"page {page}"));
            }

            // §10.2: not one page is visible under its final name before the commit.
            directory.FileNames().ShouldBe(
            [
                "invoice-1.png.rendlio-partial",
                "invoice-2.png.rendlio-partial",
                "invoice-3.png.rendlio-partial",
            ]);

            scope.CommitAll();
        }

        directory.FileNames().ShouldBe(["invoice-1.png", "invoice-2.png", "invoice-3.png"]);
    }

    [Fact]
    public void A_failure_on_the_last_page_leaves_none_of_the_earlier_pages_behind()
    {
        // All-or-nothing (§10.2 second sentence): two complete pages are not an output set.
        using var directory = new OutputDirectory();
        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("invoice-2.png"), OutputFixtures.Document("page 2"));
            Should.Throw<InvalidOperationException>(() => scope.Write(
                directory.PathTo("invoice-3.png"),
                static _ => throw new InvalidOperationException("emitter blew up on page 3")));
        }

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_resource_limit_leaves_no_temp_file_behind()
    {
        // §10.3, and the assertion every FS-12 abort fixture makes: "no output file exists
        // (including no .rendlio-partial leftovers)".
        using var directory = new OutputDirectory();
        ResourceLimitException thrown = Should.Throw<ResourceLimitException>(() =>
        {
            using var scope = new PartialOutputScope();
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(
                directory.PathTo("invoice-2.png"),
                static _ => throw new ResourceLimitException(LimitKind.Memory, 1_048_576L));
        });

        thrown.Kind.ShouldBe(LimitKind.Memory);
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_cancellation_leaves_no_temp_file_behind()
    {
        using var directory = new OutputDirectory();
        Should.Throw<OperationCanceledException>(() =>
        {
            using var scope = new PartialOutputScope();
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("invoice-2.png"), static _ => throw new OperationCanceledException());
        });

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void Abandoning_a_scope_without_committing_deletes_everything_it_wrote()
    {
        using var directory = new OutputDirectory();
        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
        }

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void Disposing_a_committed_scope_leaves_the_outputs_alone()
    {
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
        scope.CommitAll();

        scope.Dispose();
        scope.Dispose();

        directory.FileNames().ShouldBe(["invoice.pdf"]);
    }

    [Fact]
    public void The_same_output_path_cannot_be_written_twice_in_one_scope()
    {
        // Two writers would share one temp file, so the second would silently replace the first.
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));

        ReservedOutputPathException refusal = Should.Throw<ReservedOutputPathException>(
            () => scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("again")));
        refusal.Message.ShouldBe("this run would write 'invoice.pdf', and that is another file of this same run");
        refusal.Remedy.ShouldContain("--emit-ir");
    }

    [Fact]
    public void Two_output_paths_differing_only_in_case_cannot_be_written_in_one_scope()
    {
        // On a case-insensitive volume these are one file, so the guard above has to fold case
        // or it lets exactly the collision it exists to stop straight through: the pre-write
        // delete of §10.1 would then remove the first document's flushed temp file, CreateNew
        // would not fire either, and the commit would put document 2's bytes on document 1's
        // final path before failing. Case folding is a volume property, not a platform one
        // (NTFS can be case-sensitive, APFS is usually not), so the refusal is unconditional.
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("document 1"));

        Should.Throw<ReservedOutputPathException>(
            () => scope.Write(directory.PathTo("INVOICE.PDF"), OutputFixtures.Document("document 2")));

        // Nothing was disturbed: document 1's temp file is still the only thing on disk.
        directory.FileNames().ShouldBe(["invoice.pdf.rendlio-partial"]);
        scope.FinalPaths.Count.ShouldBe(1);

        scope.CommitAll();
        directory.Read("invoice.pdf").ShouldBe("document 1");
    }

    [Fact]
    public void A_reserved_file_that_moves_under_an_output_before_the_commit_is_not_replaced()
    {
        // The last look, immediately before the rename. Nothing in the names could tell: when the
        // page was written its place was free, and the workbook was somewhere else.
        using var directory = new OutputDirectory();
        string book = directory.Plant("Book.xlsx", "the workbook");
        string page = directory.PathTo("page-2.png");
        directory.Plant("page-1.png", "an older page");
        using (var scope = new PartialOutputScope())
        {
            scope.Reserve(book, "the input workbook itself");
            scope.Write(directory.PathTo("page-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(page, OutputFixtures.Document("page 2"));
            File.Move(book, page);

            Should.Throw<ReservedOutputPathException>(scope.CommitAll)
                .Message.ShouldContain("'page-2.png', and that is the input workbook itself");
        }

        directory.Read("page-2.png").ShouldBe("the workbook");
        directory.Read("page-1.png").ShouldBe("an older page", "every file is looked at before the first rename.");
        directory.FileNames().ShouldBe(["page-1.png", "page-2.png"]);
    }

    [Fact]
    public void A_reserved_path_whose_file_was_saved_anew_is_still_reserved()
    {
        // Many programs save by writing a new file and renaming it, so the file is another one and
        // the path is the same.
        using var directory = new OutputDirectory();
        string book = directory.Plant("Book.xlsx", "the workbook");
        string output = directory.PathTo("out.pdf");
        using (var scope = new PartialOutputScope())
        {
            scope.Reserve(book, "the input workbook itself");
            scope.Write(output, OutputFixtures.Document("%PDF"));
            File.Move(directory.Plant("new.xlsx", "saved anew"), book, overwrite: true);
            Shell.HardLink(book, output);

            Should.Throw<ReservedOutputPathException>(scope.CommitAll);
        }

        directory.Read("out.pdf").ShouldBe("saved anew");
    }

    [Fact]
    public void Two_names_that_share_one_temp_file_are_refused_before_the_first_is_lost()
    {
        // What a volume does that takes an accent written in two ways for one name. A link stands in
        // for it: this suite cannot count on such a volume.
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("a.png"), OutputFixtures.Document("page 1"));
        Shell.HardLink(directory.PathTo("a.png.rendlio-partial"), directory.PathTo("b.png.rendlio-partial"));

        Should.Throw<ReservedOutputPathException>(
                () => scope.Write(directory.PathTo("b.png"), OutputFixtures.Document("page 2")))
            .Message.ShouldContain("another file of this same run");

        scope.CommitAll();
        directory.Read("a.png").ShouldBe("page 1");
    }

    [Fact]
    public void An_output_path_carrying_the_partial_suffix_in_any_case_is_refused()
    {
        // Same volume-not-platform reasoning: 'page-1.png.RENDLIO-PARTIAL' and the suffix this
        // scope generates are one file where case folds.
        using var directory = new OutputDirectory();

        Should.Throw<ArgumentException>(
            () => PartialOutputScope.PartialPathFor(directory.PathTo("page-1.png.RENDLIO-PARTIAL")));
    }

    [Fact]
    public void A_committed_scope_refuses_further_work()
    {
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();
        scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
        scope.CommitAll();

        Should.Throw<InvalidOperationException>(
            () => scope.Write(directory.PathTo("second.pdf"), OutputFixtures.Document("%PDF")));
        Should.Throw<InvalidOperationException>(scope.CommitAll);
    }

    [Fact]
    public void A_disposed_scope_refuses_further_work()
    {
        using var directory = new OutputDirectory();
        using var scope = new PartialOutputScope();
        scope.Dispose();

        Should.Throw<ObjectDisposedException>(
            () => scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF")));
        Should.Throw<ObjectDisposedException>(scope.CommitAll);
    }

    [Theory]
    [InlineData("a folder in the way", TransientLockRetry.DefaultRetries)]
    [InlineData("a read-only file", TransientLockRetry.DefaultRetries)]
    [InlineData("a file held open for reading", TransientLockRetry.DefaultRetries)]
    [InlineData("a file held open that others may delete", TransientLockRetry.DefaultRetries)]
    [InlineData("a temp file that is gone", 0)]
    public void A_set_that_cannot_be_finished_leaves_the_older_files_as_they_were(string obstacle, int expectedWaits)
    {
        // Every document is looked at before the first rename. Without that, page 1 had taken the
        // place of the older page 1 by the time page 2 was refused, and the older one was lost.
        bool rename = obstacle is not ("a folder in the way" or "a temp file that is gone");
        if (rename && !OperatingSystem.IsWindows())
        {
            // A rename there does not ask the file it replaces.
            return;
        }

        using var directory = new OutputDirectory();
        directory.Plant("invoice-1.png", "older page 1");
        directory.Plant("invoice-3.png", "older page 3");
        string middle = directory.PathTo("invoice-2.png");
        FileStream? held = null;
        if (obstacle == "a folder in the way")
        {
            directory.PlantDirectory("invoice-2.png");
        }
        else
        {
            directory.Plant("invoice-2.png", "older page 2");
        }

        if (obstacle == "a read-only file")
        {
            File.SetAttributes(middle, FileAttributes.ReadOnly);
        }

        if (obstacle.StartsWith("a file held open", StringComparison.Ordinal))
        {
            held = new FileStream(middle, FileMode.Open, FileAccess.Read, obstacle.EndsWith("delete", StringComparison.Ordinal)
                ? FileShare.ReadWrite | FileShare.Delete
                : FileShare.Read);
        }

        List<TimeSpan> waits = [];
        try
        {
            using var scope = new PartialOutputScope(null, Retry(waits));
            foreach (int page in new[] { 1, 2, 3 })
            {
                scope.Write(directory.PathTo($"invoice-{page}.png"), OutputFixtures.Document($"page {page}"));
            }

            if (obstacle == "a temp file that is gone")
            {
                File.Delete(directory.PathTo("invoice-2.png.rendlio-partial"));
            }

            Record.Exception(scope.CommitAll).ShouldBeAssignableTo<SystemException>();
            scope.IsCommitted.ShouldBeFalse();
        }
        finally
        {
            held?.Dispose();
            if (File.Exists(middle))
            {
                File.SetAttributes(middle, FileAttributes.Normal);
            }
        }

        waits.Count.ShouldBe(expectedWaits, "the budget is paid once, for the file that refuses.");
        directory.Read("invoice-1.png").ShouldBe("older page 1");
        directory.Read("invoice-3.png").ShouldBe("older page 3");
        directory.FileNames().ShouldAllBe(static name => !name.EndsWith(".rendlio-partial", StringComparison.Ordinal));
        if (File.Exists(middle))
        {
            directory.Read("invoice-2.png").ShouldBe("older page 2");
        }
    }

    [Fact]
    public void A_file_opened_after_the_look_still_undoes_the_set_and_the_count_says_what_is_gone()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // FS-12 OPEN-9's rest: no file system renames several files at once, so a program can open
        // page 2 after it was looked at and before its rename. The locks move from inside the
        // retry's waits, which is the one place that sits between the two.
        using var directory = new OutputDirectory();
        string first = directory.Plant("invoice-1.png", "older page 1");
        string second = directory.Plant("invoice-2.png", "older page 2");
        FileStream? held = Hold(second);
        int wait = 0;
        TransientLockRetry retry = new(
            TransientLockRetry.DefaultRetries,
            TransientLockRetry.DefaultFirstDelay,
            _ =>
            {
                wait++;
                if (wait <= 2)
                {
                    // 1: page 2 was refused at the look. 2: page 1 was refused at its rename.
                    held?.Dispose();
                    held = Hold(wait == 1 ? first : second);
                }
            });

        try
        {
            using var scope = new PartialOutputScope(null, retry);
            scope.Write(first, OutputFixtures.Document("page 1"));
            scope.Write(second, OutputFixtures.Document("page 2"));

            Should.Throw<UnauthorizedAccessException>(scope.CommitAll);
            scope.RefusedWrite.ShouldNotBeNull().Path.ShouldBe(second);
            scope.RefusedWrite.Value.Replaced.ShouldBe(1);
        }
        finally
        {
            held?.Dispose();
        }

        directory.FileNames().ShouldBe(["invoice-2.png"]);
        directory.Read("invoice-2.png").ShouldBe("older page 2");

        static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    [Theory]
    [InlineData(0, "No document was written.")]
    [InlineData(1, "No document was written. An older file this run had already replaced is gone.")]
    [InlineData(12, "No document was written. 12 older files this run had already replaced are gone.")]
    public void A_refusal_says_what_became_of_the_older_files(int replaced, string ending)
    {
        new OutputNotWritableException("page-20.png", new UnauthorizedAccessException(), replaced)
            .Remedy.ShouldEndWith(ending);
        new ReservedOutputPathException("page-20.png", "the input workbook itself", replaced)
            .Remedy.ShouldEndWith(ending);
    }

    [Fact]
    public void A_promotion_whose_temp_file_is_gone_leaves_nothing_of_the_set()
    {
        using var directory = new OutputDirectory();
        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("invoice-2.png"), OutputFixtures.Document("page 2"));
            File.Delete(directory.PathTo("invoice-2.png.rendlio-partial"));

            Should.Throw<FileNotFoundException>(scope.CommitAll);
            scope.IsCommitted.ShouldBeFalse();
        }

        // Refused before page 1 was promoted; nothing at all survives the failure.
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_promotion_whose_temp_file_is_gone_does_not_spend_the_retry_budget()
    {
        // Waiting cannot make a deleted temp file reappear, so it must not pay for the retry.
        using var directory = new OutputDirectory();
        List<TimeSpan> waits = [];

        using (var scope = new PartialOutputScope(null, Retry(waits)))
        {
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("invoice-2.png"), OutputFixtures.Document("page 2"));
            File.Delete(directory.PathTo("invoice-2.png.rendlio-partial"));

            Should.Throw<FileNotFoundException>(scope.CommitAll);
        }

        waits.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_final_path_that_can_never_be_replaced_fails_only_after_the_whole_retry_budget()
    {
        // A directory in the way of an output is permanent, and managed code cannot tell it from
        // a lock that is about to be released — so it pays the whole budget and then fails exactly
        // as it failed before the retry existed. That cost is the deliberate half of FS-12 §10's
        // trade (OPEN-10 asks whether a pre-flight check should remove it); this is what makes it
        // visible if it ever changes.
        using var directory = new OutputDirectory();
        directory.PlantDirectory("invoice.pdf");

        List<TimeSpan> waits = [];
        using (var scope = new PartialOutputScope(null, Retry(waits)))
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));

            Exception? refusal = Record.Exception(scope.CommitAll);
            refusal.ShouldNotBeNull();
            refusal.ShouldBeAssignableTo<SystemException>();
            scope.IsCommitted.ShouldBeFalse();
        }

        waits.Count.ShouldBe(TransientLockRetry.DefaultRetries);

        // Nothing was promoted, so there was nothing to roll back — and §10.3 still took the temp
        // file with it.
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void The_scope_a_real_run_builds_retries_without_a_test_handing_it_a_schedule()
    {
        // Every other retry test injects its schedule, so all of them stay green if the public
        // constructor stops passing TransientLockRetry.Default — which would silently restore the
        // single attempt this WI exists to remove, on the one code path a conversion actually
        // takes (OutputProtocol builds the scope through `new(governor)`).
        //
        // The seam is unavailable here by construction, so the pin is the wall clock: the same
        // permanent refusal that A_final_path_that_can_never_be_replaced_fails_only_after_the_whole_retry_budget
        // counts at DefaultRetries waits schedules DefaultTotalDelay of Thread.Sleep, and
        // Thread.Sleep never returns before it is asked to.
        //
        // Only CommitAll is timed, and only after an identical scope has run the whole path once
        // through an injected no-wait retry. Creating the temp file and JITting the commit cost
        // tens of milliseconds cold — enough to approach the floor on their own, which would make
        // the pin pass on a scope that never retried. Warm, and with the write outside the
        // measurement, a refusal that is not retried returns in about a millisecond, so half the
        // published budget sits two orders of magnitude above the negative case.
        using var directory = new OutputDirectory();
        directory.PlantDirectory("warm-up.pdf");
        directory.PlantDirectory("invoice.pdf");

        using (var warmUp = new PartialOutputScope(null, new TransientLockRetry(
            TransientLockRetry.DefaultRetries, TimeSpan.Zero, static _ => { })))
        {
            warmUp.Write(directory.PathTo("warm-up.pdf"), OutputFixtures.Document("%PDF"));
            Record.Exception(warmUp.CommitAll).ShouldNotBeNull();
        }

        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));

            long before = Stopwatch.GetTimestamp();
            Exception? refusal = Record.Exception(scope.CommitAll);
            TimeSpan elapsed = Stopwatch.GetElapsedTime(before);

            refusal.ShouldNotBeNull();
            scope.IsCommitted.ShouldBeFalse();
            elapsed.ShouldBeGreaterThan(TransientLockRetry.DefaultTotalDelay / 2);
        }

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_page_that_can_never_be_promoted_keeps_the_earlier_pages_out_after_the_whole_budget()
    {
        // A permanent refusal looks like a lock, so the look before the first rename waits the
        // whole budget for it; and then no page is there, both temp files go, and the destination
        // is as the run found it.
        using var directory = new OutputDirectory();
        directory.PlantDirectory("invoice-2.png");

        List<TimeSpan> waits = [];
        using (var scope = new PartialOutputScope(null, Retry(waits)))
        {
            scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("invoice-2.png"), OutputFixtures.Document("page 2"));

            Exception? refusal = Record.Exception(scope.CommitAll);
            refusal.ShouldNotBeNull();
            scope.IsCommitted.ShouldBeFalse();
        }

        // Once, for page 2: the budget is per refused operation and not per commit.
        waits.Count.ShouldBe(TransientLockRetry.DefaultRetries);

        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_temp_file_disposal_can_never_delete_exhausts_the_budget_and_still_does_not_throw()
    {
        // §10.3's cleanup is the one place the retry runs inside a catch, and both halves of that
        // matter: it has to spend the budget (the promise is "no leftover", not "usually no
        // leftover") and it has to stay silent afterwards, because a disposal that threw would
        // replace the ResourceLimitException the report has to name. Swapping the temp file for a
        // directory once the write has closed it is the permanent, every-platform version of the
        // scanner lock the retry exists for.
        using var directory = new OutputDirectory();
        string partial = directory.PathTo("invoice.pdf" + PartialOutputScope.PartialSuffix);

        List<TimeSpan> waits = [];
        var scope = new PartialOutputScope(null, Retry(waits));
        try
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));

            File.Delete(partial);
            Directory.CreateDirectory(partial);

            Record.Exception(scope.Dispose).ShouldBeNull();
        }
        finally
        {
            scope.Dispose();
        }

        waits.Count.ShouldBe(TransientLockRetry.DefaultRetries);

        // The delete never succeeded — otherwise the assertion above would be measuring a retry
        // that had nothing to retry. Disposal is idempotent, so the finally above added no waits.
        Directory.Exists(partial).ShouldBeTrue();
    }

    [Fact]
    public void A_buffered_document_reaches_its_destination_only_on_commit()
    {
        // §10.5: stdout is buffered whole and emitted only on success.
        using var destination = new MemoryStream();
        using (var scope = new PartialOutputScope())
        {
            scope.WriteBuffered(destination, OutputFixtures.Document("%PDF-1.7"));
            destination.Length.ShouldBe(0);

            scope.CommitAll();
        }

        OutputFixtures.Utf8.GetString(destination.ToArray()).ShouldBe("%PDF-1.7");
    }

    [Fact]
    public void An_abandoned_buffered_document_is_never_emitted()
    {
        using var destination = new MemoryStream();
        using (var scope = new PartialOutputScope())
        {
            scope.WriteBuffered(destination, OutputFixtures.Document("%PDF-1.7"));
        }

        destination.Length.ShouldBe(0);
    }

    [Fact]
    public void Buffered_documents_are_emitted_in_write_order()
    {
        using var destination = new MemoryStream();
        using (var scope = new PartialOutputScope())
        {
            scope.WriteBuffered(destination, OutputFixtures.Document("first "));
            scope.WriteBuffered(destination, OutputFixtures.Document("second"));
            scope.CommitAll();
        }

        OutputFixtures.Utf8.GetString(destination.ToArray()).ShouldBe("first second");
    }

    [Fact]
    public void A_buffered_document_is_not_emitted_when_a_file_document_fails_to_promote()
    {
        // The renames come first precisely so this holds: a write to someone else's stream
        // cannot be taken back, a rename can.
        using var directory = new OutputDirectory();
        using var destination = new MemoryStream();

        using (var scope = new PartialOutputScope())
        {
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
            scope.WriteBuffered(destination, OutputFixtures.Document("%PDF"));
            File.Delete(directory.PathTo("invoice.pdf.rendlio-partial"));

            Should.Throw<FileNotFoundException>(scope.CommitAll);
        }

        destination.Length.ShouldBe(0);
    }

    [Fact]
    public void An_unwritable_destination_is_refused_before_the_document_is_produced()
    {
        using var scope = new PartialOutputScope();
        using var destination = new MemoryStream(new byte[8], writable: false);
        int bodyCalls = 0;

        Should.Throw<ArgumentException>(() => scope.WriteBuffered(destination, _ => bodyCalls++));

        bodyCalls.ShouldBe(0);
    }

    [Fact]
    public void A_governor_checkpoint_runs_after_each_completed_document()
    {
        // §6 item 4's per-page cadence, threaded through the scope: it is what makes §10.5's
        // "counted against the memory cap" true rather than decorative. A one-byte cap is over
        // the working set of any process that can run this test.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor =
            OutputFixtures.Governor(ResourceLimits.Defaults with { MaxMemoryBytes = 1L });

        ResourceLimitException thrown = Should.Throw<ResourceLimitException>(() =>
        {
            using var scope = new PartialOutputScope(governor);
            scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
        });

        thrown.Kind.ShouldBe(LimitKind.Memory);
        thrown.Fault.Code.ShouldBe(SecurityWarnings.MemoryCapExceeded);

        // The document was complete on disk when the checkpoint refused it; §10.3 still applies.
        directory.FileNames().ShouldBeEmpty();
    }

    /// <summary>A busy disk takes half a minute for the largest documents, so their parts are stored one by one.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(PartialOutputScope.CheckpointBytes, 1)]
    [InlineData(PartialOutputScope.CheckpointBytes + 1, 2)]
    [InlineData((3 * PartialOutputScope.CheckpointBytes) + 7, 4)]
    public void A_governor_checkpoint_runs_between_the_parts_of_a_large_document(int length, int asked)
    {
        byte[] document = new byte[length];
        new Random(1).NextBytes(document);
        using var directory = new OutputDirectory();

        int calls = 0;
        bool refused = false;
        using ResourceGovernor governor = OutputFixtures.Governor(
            new FakeTimeProvider(),
            ResourceLimits.Defaults with { MaxMemoryBytes = 1_000L },
            () =>
            {
                calls++;
                return refused ? 2_000L : 0L;
            },
            static () => { });

        using (var scope = new PartialOutputScope(governor))
        {
            scope.WriteWhole(directory.PathTo("invoice.pdf"), document);
            calls.ShouldBe(asked);
            scope.CommitAll();
        }

        File.ReadAllBytes(directory.PathTo("invoice.pdf")).ShouldBe(document);

        refused = true;
        Should.Throw<ResourceLimitException>(() =>
        {
            using var scope = new PartialOutputScope(governor);
            scope.WriteWhole(directory.PathTo("second.pdf"), document);
        });
        directory.FileNames().ShouldBe(["invoice.pdf"]);
    }

    [Fact]
    public void A_governor_checkpoint_runs_after_each_buffered_document()
    {
        using var destination = new MemoryStream();
        using ResourceGovernor governor =
            OutputFixtures.Governor(ResourceLimits.Defaults with { MaxMemoryBytes = 1L });

        Should.Throw<ResourceLimitException>(() =>
        {
            using var scope = new PartialOutputScope(governor);
            scope.WriteBuffered(destination, OutputFixtures.Document("%PDF"));
        });

        destination.Length.ShouldBe(0);
    }

    [Fact]
    public void No_governor_means_no_checkpoint()
    {
        // The scope is usable on its own — the report writer of §10.4 uses it without a
        // governor, so that a breached limit cannot also refuse the report explaining it.
        using var directory = new OutputDirectory();
        using (var scope = new PartialOutputScope(null))
        {
            scope.Write(directory.PathTo("report.json"), OutputFixtures.Document("{}"));
            scope.CommitAll();
        }

        directory.FileNames().ShouldBe(["report.json"]);
    }

    /// <summary>
    /// FS-12 §10's retry with the waiting taken out, so a test can assert that an operation went
    /// through it without living through the backoff.
    /// </summary>
    /// <param name="waits">Collects every delay the retry asks for, in order.</param>
    /// <returns>The retry.</returns>
    private static TransientLockRetry Retry(List<TimeSpan> waits) =>
        new(TransientLockRetry.DefaultRetries, TransientLockRetry.DefaultFirstDelay, waits.Add);
}
