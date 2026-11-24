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
/// <para><strong>Every thread here is a <see cref="Worker"/>.</strong> Its remark carries the two
/// ways a row can otherwise destroy its own failure message: an assertion thrown on a thread of its
/// own takes the test host down, and a <c>finally</c> that joins a worker an earlier assertion
/// stopped from starting throws over the sentence that would have explained it.</para>
/// <para><strong>The last two rows pin the two call sites that actually reddened.</strong>
/// RE-1096's <c>HRN015</c> came out of FS-13 §3 step 4 and step 5, not out of a direct call to
/// <see cref="PdfTextExtraction.Extract"/> — so every row above would stay green if either step
/// were given a reader of its own. <see cref="OracleRegionMasks.Collect"/> and
/// <see cref="TextLayer.Extract"/> are therefore held to the same wait, by the entry point the
/// pipeline reaches them through.</para>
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

        var reader = new Worker(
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

        reader.Rethrow();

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

        var holder = new Worker(
            "gate-holder",
            () =>
            {
                lock (PdfTextExtraction.Gate)
                {
                    acquired.Set();
                    release.Wait(Released);
                }
            });

        var caller = new Worker(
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
            // Both joins are reached even when `acquired` failed above and `caller` was therefore
            // never started -- Worker.Join returns rather than throwing over that message.
            release.Set();
            holder.Join(Released);
            caller.Join(Released);
        }

        holder.Rethrow();
        caller.Rethrow();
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
        var readers = new Worker[Readers];

        for (int index = 0; index < Readers; index++)
        {
            int slot = index;
            readers[slot] = new Worker(
                "reader-" + slot.ToString(CultureInfo.InvariantCulture),
                () =>
                {
                    // Its own copy, so nothing but PdfPig's own state is shared between readers.
                    byte[] mine = (byte[])oracle.Clone();
                    barrier.SignalAndWait();
                    answers[slot] = Text(PdfTextExtraction.Extract(mine));
                });

            // Started unconditionally, in the same iteration, which is what lets the assertion
            // below read Worker.Join's answer as "finished in time" rather than "or never ran".
            readers[slot].Start();
        }

        foreach (Worker reader in readers)
        {
            reader.Join(Released).ShouldBeTrue("a reader did not finish");
        }

        foreach (Worker reader in readers)
        {
            reader.Rethrow();
        }

        expected.ShouldNotBeEmpty();
        answers.ShouldAllBe(answer => answer == expected);
    }

    [Fact]
    public void Step_4s_oracle_region_masks_wait_for_the_gate_like_any_other_read()
    {
        TheStepWaitsWhileTheGateIsHeld(
            nameof(Step_4s_oracle_region_masks_wait_for_the_gate_like_any_other_read),
            static oracle =>
            {
                RegionSourceOutcome outcome = new OracleRegionMasks(oracle).Collect();
                string count = outcome.Regions.Count.ToString(CultureInfo.InvariantCulture);

                return outcome.Available
                    ? "read: " + count + " regions"
                    : "unreadable: " + outcome.UnavailableReason;
            });
    }

    [Fact]
    public void Step_5s_text_layer_waits_for_the_gate_like_any_other_read()
    {
        TheStepWaitsWhileTheGateIsHeld(
            nameof(Step_5s_text_layer_waits_for_the_gate_like_any_other_read),
            static oracle =>
            {
                DocumentText text = TextLayer.Extract(oracle);
                string count = text.Pages.Count.ToString(CultureInfo.InvariantCulture);

                return text.Readable
                    ? "read: " + count + " pages"
                    : "unreadable: " + text.Unreadable;
            });
    }

    /// <summary>
    /// Holds <see cref="PdfTextExtraction.Gate"/> and asserts that one pipeline step waits for it.
    /// </summary>
    /// <param name="name">The worker's thread name, so a stuck run names who is stuck.</param>
    /// <param name="step">The step, as the description of what it read.</param>
    /// <remarks>
    /// <para>The same shape as the first row, and a different subject. That row pins the reader;
    /// this one pins that a step still goes through it. The distinction is the whole reason these
    /// two exist: the reader can keep its lock while a step stops calling it, and RE-1096's
    /// <c>HRN015</c> was raised by a step — <see cref="OracleRegionMasks.Collect"/> reading step 4's
    /// masks, <see cref="TextLayer.Extract"/> reading step 5's text — rather than by a caller of
    /// <see cref="PdfTextExtraction.Extract"/>.</para>
    /// <para>What reddens it is a step routed around that reader: a <c>PdfDocument.Open</c> in place
    /// of the call, or a second reader with a gate of its own. What does NOT redden it is an open
    /// ADDED beside the call it keeps — the step would still wait on the call — which is the residue
    /// <see cref="PdfTextExtraction.Gate"/>'s remark leaves unpinned for the tree at large, and
    /// these two rows narrow it only for these two methods.</para>
    /// </remarks>
    private static void TheStepWaitsWhileTheGateIsHeld(string name, Func<byte[], string> step)
    {
        byte[] oracle = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);

        // Warm outside the gate, for the reason the first row gives — and the answer is kept, so
        // that what waited below is known to have been a real read of this document rather than a
        // refusal that never reached PdfPig at all.
        string expected = step(oracle);
        expected.ShouldStartWith("read: ");

        using var started = new ManualResetEventSlim(false);
        using var finished = new ManualResetEventSlim(false);
        string? answer = null;

        var reader = new Worker(
            name,
            () =>
            {
                started.Set();
                answer = step(oracle);
                finished.Set();
            });

        try
        {
            lock (PdfTextExtraction.Gate)
            {
                reader.Start();
                started.Wait(Released).ShouldBeTrue("the step's thread never ran");

                finished.Wait(Held).ShouldBeFalse(
                    "the step read a document while another holder of the gate was inside PdfPig");
            }

            finished.Wait(Released).ShouldBeTrue("the step did not finish after the gate was freed");
        }
        finally
        {
            reader.Join(Released);
        }

        reader.Rethrow();

        // Not vacuous twice over: the step ran, and it read the same document the warm-up did.
        answer.ShouldBe(expected);
    }

    /// <summary>
    /// A background thread that survives every way a row here can leave early.
    /// </summary>
    /// <remarks>
    /// <para>Two hazards, and both of them destroy a message rather than a result, which is the
    /// harm RE-1096 itself was filed for — a red that names something other than its cause.</para>
    /// <para><strong>An assertion that throws on its own thread</strong> is an unhandled exception,
    /// and an unhandled exception on any thread takes the test host down with it: the
    /// <c>TRN003</c> a whole run has no verdict after. So <see cref="Start"/>'s body is caught and
    /// <see cref="Rethrow"/> raises it on the test thread, where xUnit can attribute it.</para>
    /// <para><strong>A <c>finally</c> reached by a failed assertion</strong> may find this worker
    /// never started — the assertion that failed can be the one guarding the start. <c>Thread.Join</c>
    /// on an unstarted thread throws <see cref="ThreadStateException"/>, which then replaces the
    /// assertion message on its way out. <see cref="Join"/> knows whether <see cref="Start"/> was
    /// called and returns rather than throwing, so a cleanup path never speaks over the failure that
    /// sent it there. Measured on review round 1: forcing the second row's wait to zero reported
    /// "Thread has not been started" and never printed "the gate was never taken".</para>
    /// <para>The alternative — starting every worker before the first assertion — is rejected on
    /// purpose: the second row's caller must not reach the gate until the holder has it, or the
    /// mutation that row exists to catch would escape.</para>
    /// </remarks>
    private sealed class Worker
    {
        private readonly Thread thread;
        private Exception? thrown;
        private bool started;

        /// <summary>Prepares a worker, without starting it.</summary>
        /// <param name="name">Its thread name, so a stuck run names who is stuck.</param>
        /// <param name="body">What it does.</param>
        internal Worker(string name, Action body)
        {
            thread = new Thread(() =>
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
        }

        /// <summary>Starts it.</summary>
        internal void Start()
        {
            started = true;
            thread.Start();
        }

        /// <summary>
        /// Waits for it to finish, or returns at once when it was never started.
        /// </summary>
        /// <param name="timeout">How long to wait.</param>
        /// <returns>
        /// <see langword="false"/> only when a worker that WAS started did not finish in time. A
        /// worker that never started has nothing to wait for and reports true, so callers that
        /// assert on this value start theirs unconditionally.
        /// </returns>
        internal bool Join(TimeSpan timeout) => !started || thread.Join(timeout);

        /// <summary>Re-raises what it caught, with its own stack kept, or returns.</summary>
        internal void Rethrow()
        {
            if (thrown is not null)
            {
                ExceptionDispatchInfo.Capture(thrown).Throw();
            }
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
