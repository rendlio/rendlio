using Microsoft.Extensions.Hosting;
using Rendlio.Playground.Worker;

// The FS-16 converter worker: the §4 queue consumer and the §5 job contract. B2-04 lands steps 1-4
// and 9 — the status documents, the child-process invocation, the exit-code mapping, the hard kill,
// the poison path and the tmpfs lifecycle. B2-04b plugs the Azure storage adapters into the two ports
// this host registers; B2-05 fills in steps 5, 6 and 8; B2-14 fills in step 7.
//
// The composition itself is in WorkerHost so the test suite boots the deployed graph rather than a
// rebuilt approximation of it.
await WorkerHost.Build(args).RunAsync().ConfigureAwait(false);
