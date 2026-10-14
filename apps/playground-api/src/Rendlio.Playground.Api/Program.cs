using Rendlio.Playground.Api;

// The FS-16 §3 playground API. B2-07 lands the error envelope, the §3.3 sample gallery, the §3.1
// kill switch and the first rung of the conversion and diagnose ladders; B2-09 adds the §3.2 status
// route, whose blob reads and SAS minting wait on an adapter registered into this same host; B2-08
// and B2-10 plug the rest of the two POST ladders into it.
//
// The composition itself is in PlaygroundApiHost so the test suite boots the deployed pipeline
// rather than a rebuilt approximation of it.
await PlaygroundApiHost.Build(args).RunAsync().ConfigureAwait(false);
