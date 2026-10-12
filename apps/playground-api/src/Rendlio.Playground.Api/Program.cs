using Rendlio.Playground.Api;

// The FS-16 §3 playground API. B2-07 lands the error envelope, the §3.3 sample gallery, the §3.1
// kill switch and the first rung of the conversion and diagnose ladders; B2-08, B2-09 and B2-10 plug
// the rest of those ladders into this same host.
//
// The composition itself is in PlaygroundApiHost so the test suite boots the deployed pipeline
// rather than a rebuilt approximation of it.
await PlaygroundApiHost.Build(args).RunAsync().ConfigureAwait(false);
