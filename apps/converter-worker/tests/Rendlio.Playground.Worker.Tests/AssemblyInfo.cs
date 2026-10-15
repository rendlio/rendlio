// Serial, deliberately. Two kinds of test here reach outside their own object graph: several start a
// real child process (the FS-16 §5 step 3 seam is a process boundary, and faking it would test the
// mapping rather than the contract), and two set process-wide environment variables to prove the
// child's environment is BUILT rather than inherited. Neither is safe to interleave with an
// unbounded number of siblings — and the whole suite runs in seconds, so the parallelism was not
// buying much.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
