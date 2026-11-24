using System.Globalization;
using System.Runtime.ExceptionServices;

namespace Rendlio.Harness;

/// <summary>
/// <see cref="PdfTextExtraction.Gate"/> — the mutual exclusion RE-1096 put in front of PdfPig, and
/// the agreement between readers that it buys.
/// </summary>
/// <remarks>
/// <para><strong>What RE-1096 was.</strong> PdfPig 0.1.15 carries state that outlives a document.
/// Measured on cold processes whose threads each held their own bytes and their own
/// <c>PdfDocument</c> — so that nothing but PdfPig was shared — concurrent first reads surfaced as
/// <c>InvalidOperationException: Could not find the font with name /F1 in the resource store. It has
/// not been loaded yet.</c>, three times in about two hundred, and as about one whole-suite run in
/// four. Which structure loses the race is not established; <see cref="PdfTextExtraction.Gate"/>'s
/// remark carries the measurements, including the three candidates that were closed.</para>
/// <para><strong>Why the pin is the lock and not the symptom.</strong> Only the first read of a
/// process is exposed, and a test cannot arrange to be it — every other row in this assembly may
/// already have warmed the caches, and a whole assembly gets one cold start. So a row that ran N
/// extractions and asserted they all succeeded would pass with the gate removed, which is no pin at
/// all. What is deterministic is the exclusion itself: with the gate held, a reader must wait, and
/// with the gate gone it must not.</para>
/// <para><strong>Every thread here reports through <see cref="Run"/>.</strong> An assertion that
/// threw on a thread of its own would be an unhandled exception, and an unhandled exception on any
/// thread takes the test host down with it — which is the <c>TRN003</c> a whole run has no verdict
/// after. So each body is caught, and the test thread is where it is raised.</para>
/// </remarks>
public sealed class PdfTextExtractionGateTests
{
    /// <summary>How long a blocked reader is watched for before it is called blocked.</summary>
    /// <remarks>
    /// Generous against the read it is measured against. The fixture is 965 bytes on one page and
    /// the warm-up below has already paid for the JIT and for PdfPig's caches, so an ungated read of
    /// it returns in single-digit milliseconds; a second is two orders of magnitude of headroom.
    /// Erring long costs this row a second of wall time and errs towards passing on a loaded box,
    /// which is the safe direction — a pin that went red because a machine was busy would be the
    /// very defect it exists to remove.
    /// </remarks>
    private static readonly TimeSpan Held = TimeSpan.FromSeconds(1);

    /// <summary>How long a thread is then given to finish, once nothing is holding it up.</summary>
    private static readonly TimeSpan Released = TimeSpan.FromSeconds(60);

    [Fact]
    public void A_read_waits_while_the_gate_is_held_and_finishes_once_it_is_free()
    {
        byte[] oracle = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);

        // Warm first, outside the gate: it is the second read of this document that is fast, and the
        // assertion below is about a reader that is slow only because it is waiting.
        PdfTextExtraction.Extract(oracle).Document.ShouldNotBeNull();

        using var started = new ManualResetEventSlim(false);
        using var finished = new ManualResetEventSlim(false);
        PdfTextResult? read = null;

        (Thread reader, Func<Exception?> reported) = Run(
            nameof(A_read_waits_while_the_gate_is_held_and_finishes_once_it_is_free),
            () =>
            {
                started.Set();
                read = PdfTextExtraction.Extract(oracle);
                finished.Set();
            });

        try
        {
            lock (PdfTextExtraction.Gate)
            {
                reader.Start();
                started.Wait(Released).ShouldBeTrue("the reader thread never ran");

                // Take the `lock` out of Extract and this is the line that fails: the reader gets
                // its answer out of a warm 965-byte document in milliseconds and sets the event.
                finished.Wait(Held).ShouldBeFalse(
                    "a read entered PdfPig while another holder of the gate was inside it");
            }

            finished.Wait(Released).ShouldBeTrue("the reader did not finish after the gate was freed");
        }
        finally
        {
            reader.Join(Released);
        }

        Raise(reported());

        // Not vacuous: what waited was a real read, not a refusal that returned before the gate.
        read.ShouldNotBeNull().Document.ShouldNotBeNull();
    }

    [Fact]
    public void An_argument_is_refused_without_waiting_for_the_gate()
    {
        // Extract validates and observes cancellation before it queues, so what a caller pays to be
        // told "null" is not a function of what another thread is doing. The gate has to be held by
        // ANOTHER thread for that to be observable: Lock is re-entrant, so a holder asking itself
        // would be admitted whichever side of the lock the checks sat on.
        using var acquired = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        using var refused = new ManualResetEventSlim(false);

        (Thread holder, Func<Exception?> held) = Run(
            "gate-holder",
            () =>
            {
                lock (PdfTextExtraction.Gate)
                {
                    acquired.Set();
                    release.Wait(Released);
                }
            });

        (Thread caller, Func<Exception?> called) = Run(
            "refused-caller",
            () =>
            {
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();

                Should.Throw<ArgumentNullException>(() => PdfTextExtraction.Extract(null!));
                Should.Throw<OperationCanceledException>(
                    () => PdfTextExtraction.Extract(
                        HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair), cancelled.Token));

                refused.Set();
            });

        try
        {
            holder.Start();
            acquired.Wait(Released).ShouldBeTrue("the gate was never taken");

            caller.Start();

            // Move either check inside the lock and this waits out the holder instead.
            refused.Wait(Held).ShouldBeTrue("a refusal queued behind another thread's read");
        }
        finally
        {
            release.Set();
            holder.Join(Released);
            caller.Join(Released);
        }

        Raise(held());
        Raise(called());
    }

    [Fact]
    public void Readers_that_start_together_all_read_the_same_document()
    {
        // The behavioural half, and deliberately not the pin — see the class remark. It cannot go
        // red on a warm process however the gate is written; what it does hold is that the gate
        // admits every caller rather than losing one, that it does not deadlock, and that a read is
        // the pure function of the bytes the reader's remark claims it is.
        const int Readers = 16;

        byte[] oracle = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);
        string expected = Text(PdfTextExtraction.Extract(oracle));

        using var barrier = new Barrier(Readers);
        string[] answers = new string[Readers];
        var threads = new Thread[Readers];
        var reports = new Func<Exception?>[Readers];

        for (int index = 0; index < Readers; index++)
        {
            int slot = index;
            (threads[slot], reports[slot]) = Run(
                "reader-" + slot.ToString(CultureInfo.InvariantCulture),
                () =>
                {
                    // Its own copy, so nothing but PdfPig's own state is shared between readers.
                    byte[] mine = (byte[])oracle.Clone();
                    barrier.SignalAndWait();
                    answers[slot] = Text(PdfTextExtraction.Extract(mine));
                });

            threads[slot].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join(Released).ShouldBeTrue("a reader did not finish");
        }

        foreach (Func<Exception?> report in reports)
        {
            Raise(report());
        }

        expected.ShouldNotBeEmpty();
        answers.ShouldAllBe(answer => answer == expected);
    }

    /// <summary>
    /// A background thread whose failure is handed back rather than thrown where nobody can catch it.
    /// </summary>
    /// <param name="name">The thread's name, so a stuck run names who is stuck.</param>
    /// <param name="body">What it does.</param>
    /// <returns>The thread, not yet started, and what it threw once it has been joined.</returns>
    private static (Thread Thread, Func<Exception?> Reported) Run(string name, Action body)
    {
        Exception? thrown = null;

        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
            catch (Exception exception)
            {
                thrown = exception;
            }
        })
        {
            IsBackground = true,
            Name = name,
        };

        return (thread, () => thrown);
    }

    /// <summary>Re-raises what a background thread caught, with its own stack kept.</summary>
    /// <param name="thrown">What it caught, or null.</param>
    private static void Raise(Exception? thrown)
    {
        if (thrown is not null)
        {
            ExceptionDispatchInfo.Capture(thrown).Throw();
        }
    }

    /// <summary>One read as a comparable string: every page's words, or the refusal.</summary>
    /// <param name="result">What the reader produced.</param>
    /// <returns>The document's words, page by page, or the reason there are none.</returns>
    private static string Text(PdfTextResult result) => result.Document is not { } document
        ? "unreadable: " + result.FailureReason
        : string.Join(
            "\n",
            document.Pages.Select(page =>
                page.Page.ToString(CultureInfo.InvariantCulture)
                + ": "
                + string.Join("|", page.Words.Select(word => word.Text))));
}
