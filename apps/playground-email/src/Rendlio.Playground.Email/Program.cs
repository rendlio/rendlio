using Rendlio.Playground.Email;

// The FS-16 §1 `playground-email` ACA Job: drain the §7 `emails` queue and send ONE transactional
// `playground-report` message per conversion through Postmark.
//
// The exit code is the contract with the platform, which is why it is returned rather than swallowed:
// zero means the queue was drained (or shutdown took the replica away) with nothing left behind, and
// non-zero means at least one message is still on the queue for a reason this execution could not
// resolve — so ACA records the execution as failed and retries it, which is safe precisely because the
// messages are still there.
//
// The composition is in EmailJobHost so the test suite boots the deployed graph rather than a rebuilt
// approximation of it.
return await EmailJobHost.RunAsync(args).ConfigureAwait(false);
