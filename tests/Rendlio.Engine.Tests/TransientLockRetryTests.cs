namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §10's bounded retry: the published schedule, which refusals are waited out and which are
/// not, and the promise that the last attempt's exception reaches the caller unchanged. The policy
/// is asserted here rather than through a real file lock because a lock is a platform semantic —
/// Windows refuses a rename onto a held destination and POSIX does not — while the policy is the
/// same code on every platform, and it is the policy a regression would break.
/// </summary>
public sealed class TransientLockRetryTests
{
    [Fact]
    public void The_default_schedule_is_the_one_FS_12_publishes()
    {
        // FS-12 §10: "4 retries, 10 ms doubling to 80 ms, so at most 150 ms of added wait per
        // refused operation". Three numbers a reader of the FS is entitled to rely on.
        TransientLockRetry.DefaultRetries.ShouldBe(4);
        TransientLockRetry.DefaultFirstDelay.ShouldBe(TimeSpan.FromMilliseconds(10));
        TransientLockRetry.DefaultTotalDelay.ShouldBe(TimeSpan.FromMilliseconds(150));
    }

    [Fact]
    public void An_operation_the_operating_system_accepts_runs_once_and_never_waits()
    {
        List<TimeSpan> waits = [];
        int attempts = 0;

        Retry(waits).Run(() => attempts++);

        attempts.ShouldBe(1);
        waits.ShouldBeEmpty();
    }

    [Fact]
    public void A_refusal_that_looks_like_a_lock_is_retried_on_the_documented_schedule()
    {
        // ERROR_ACCESS_DENIED from MoveFileEx while the destination is held open — the refusal
        // that made Committing_overwrites_an_existing_output flake, and the one §10.2's promise
        // ("a re-run replaces its own previous output") cannot survive on a single attempt.
        List<TimeSpan> waits = [];
        int attempts = 0;

        Should.Throw<UnauthorizedAccessException>(() => Retry(waits).Run(() =>
        {
            attempts++;
            throw new UnauthorizedAccessException("the destination is held open");
        }));

        waits.ShouldBe(
        [
            TimeSpan.FromMilliseconds(10),
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(40),
            TimeSpan.FromMilliseconds(80),
        ]);

        // One attempt per wait, plus the unguarded last one whose exception the caller gets.
        attempts.ShouldBe(TransientLockRetry.DefaultRetries + 1);
    }

    [Fact]
    public void A_sharing_violation_is_retried_too_because_it_is_the_same_lock()
    {
        // ERROR_SHARING_VIOLATION reaches managed code as an IOException rather than an
        // UnauthorizedAccessException, and it can come from either side of the rename. Retrying
        // only the other spelling would leave the defect reachable by the platform's choice of
        // error code.
        List<TimeSpan> waits = [];
        int attempts = 0;

        Should.Throw<IOException>(() => Retry(waits).Run(() =>
        {
            attempts++;
            throw new IOException("the file is in use by another process");
        }));

        attempts.ShouldBe(TransientLockRetry.DefaultRetries + 1);
        waits.Count.ShouldBe(TransientLockRetry.DefaultRetries);
    }

    [Fact]
    public void An_operation_accepted_on_the_last_attempt_does_not_throw()
    {
        // The whole point: a lock released while the retry was waiting means the run succeeds.
        List<TimeSpan> waits = [];
        int attempts = 0;

        Retry(waits).Run(() =>
        {
            if (++attempts <= TransientLockRetry.DefaultRetries)
            {
                throw new UnauthorizedAccessException("still held");
            }
        });

        attempts.ShouldBe(TransientLockRetry.DefaultRetries + 1);
        waits.Count.ShouldBe(TransientLockRetry.DefaultRetries);
    }

    [Fact]
    public void A_refusal_that_is_not_about_a_lock_is_not_retried()
    {
        // Waiting cannot make a deleted temp file reappear, a missing directory exist, or a path
        // shorter — and the missing-source case is the half-promoted-set path of §10.2 (OPEN-9),
        // which PartialOutputScopeTests provokes deliberately. Spending the budget on any of them
        // is pure delay added to a run that is already failing.
        AssertNotRetried(new FileNotFoundException("the temp file is gone"));
        AssertNotRetried(new DirectoryNotFoundException("the destination directory is gone"));
        AssertNotRetried(new PathTooLongException("a path never gets shorter"));

        // Not a file-system refusal at all: the protocol's operations are the only thing the
        // retry understands, so anything else is somebody else's exception to handle.
        AssertNotRetried(new InvalidOperationException("the emitter blew up"));

        static void AssertNotRetried(Exception refusal)
        {
            List<TimeSpan> waits = [];
            int attempts = 0;

            Exception? thrown = Record.Exception(() => Retry(waits).Run(() =>
            {
                attempts++;
                throw refusal;
            }));

            thrown.ShouldBeSameAs(refusal);
            attempts.ShouldBe(1);
            waits.ShouldBeEmpty();
        }
    }

    [Fact]
    public void Every_operation_starts_the_schedule_again()
    {
        // One retry is shared by every rename and every delete of a scope, so "it keeps no state
        // between operations" is a load-bearing claim rather than a note: a backoff hoisted into a
        // field would leave the second refused operation of a run starting at 80 ms and the fifth
        // starting past a second, and no existing assertion would notice because each of them
        // provokes only one refusal.
        List<TimeSpan> waits = [];
        TransientLockRetry retry = Retry(waits);

        Should.Throw<UnauthorizedAccessException>(() => retry.Run(Refuse));
        List<TimeSpan> first = [.. waits];
        waits.Clear();

        Should.Throw<UnauthorizedAccessException>(() => retry.Run(Refuse));

        waits.ShouldBe(first);
        first.ShouldBe(
        [
            TimeSpan.FromMilliseconds(10),
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(40),
            TimeSpan.FromMilliseconds(80),
        ]);

        static void Refuse() => throw new UnauthorizedAccessException("the destination is held open");
    }

    [Fact]
    public void Zero_retries_leaves_the_single_attempt_the_protocol_had_before()
    {
        List<TimeSpan> waits = [];
        int attempts = 0;

        Should.Throw<UnauthorizedAccessException>(() => Retry(waits, retries: 0).Run(() =>
        {
            attempts++;
            throw new UnauthorizedAccessException("held");
        }));

        attempts.ShouldBe(1);
        waits.ShouldBeEmpty();
    }

    [Fact]
    public void A_schedule_that_cannot_be_honoured_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(
            () => new TransientLockRetry(-1, TimeSpan.Zero, static _ => { }));
        Should.Throw<ArgumentOutOfRangeException>(
            () => new TransientLockRetry(1, TimeSpan.FromMilliseconds(-1), static _ => { }));
        Should.Throw<ArgumentNullException>(
            () => new TransientLockRetry(1, TimeSpan.Zero, null!));
    }

    /// <summary>
    /// FS-12 §10's schedule with the waiting taken out: the delays are recorded instead of slept,
    /// which is what lets these tests assert the backoff without living through it.
    /// </summary>
    /// <param name="waits">Collects every delay the retry asks for, in order.</param>
    /// <param name="retries">Retry count; the published default when omitted.</param>
    /// <returns>The retry.</returns>
    private static TransientLockRetry Retry(List<TimeSpan> waits, int retries = TransientLockRetry.DefaultRetries) =>
        new(retries, TransientLockRetry.DefaultFirstDelay, waits.Add);
}
