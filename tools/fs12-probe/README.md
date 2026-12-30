# fs12-probe — FS-12 open-decision measurement harness

A dev-time tool that produces the numbers behind FS-12's open decisions. It ships nothing, it is
never referenced from `src/`, and no gate depends on it. Its output is pasted into the decision
record it was run for; the tool is committed so the next contributor can re-derive that output instead
of trusting it.

**Decisions measured so far:** FS-12 **OPEN-1** (memory-measurement rule, resolved 2026-10-04)
and **OPEN-7** (W-code for an undecodable deflate stream, resolved 2026-10-04). Recorded run:
an internal design note.

## 1. Project shape

- `tools/fs12-probe/fs12-probe.csproj` — console app, `net10.0`, nullable enabled,
  warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace
  `Rendlio.Tools.Fs12Probe`, assembly name `fs12-probe`.
- One project reference: `src/Rendlio.Ooxml`. The `zip-corruption` verb measures how the
  **shipped** walk buckets a damaged container, so it drives `GuardedPackage` rather than a copy
  of it. No package references.
- A member of `rendlio.sln`, so `dotnet build` covers it and it cannot rot silently.
- Not analyzer-covered (it is not `src/Rendlio.*`), and unlike `tools/gen-features` that is
  load-bearing here rather than incidental — see §4.

## 2. Verbs

```
dotnet run --project tools/fs12-probe -- memory
dotnet run --project tools/fs12-probe -- zip-corruption
```

Both write Markdown tables to stdout and nothing anywhere else. Exit 0 on success, 2 on a usage
error or a missing fixture.

### `memory` — OPEN-1

Samples every candidate measurement rule across the two workloads the open decision names: a
90 MP (343 MiB) decode buffer, allocated once with `Marshal.AllocHGlobal` and once on the managed
heap, and a 10M-cell retained object model. Each step is sampled twice — once as a checkpoint
would find it, once after the forced compacting Gen2 collection of FS-12 §7 item 2 — because the
gap between those two samples is itself one of the findings.

Reported per sample: `Environment.WorkingSet`, `Process.WorkingSet64`,
`Process.PrivateMemorySize64`, `/proc/self/statm` RSS, cgroup v2 `memory.current` and
`memory.peak`, `GC.GetTotalMemory(false)`, and `GCMemoryInfo`'s `HeapSizeBytes`,
`FragmentedBytes`, `TotalCommittedBytes`, `MemoryLoadBytes` and `Index`. The `Index` column is
load-bearing: it is what shows `HeapSizeBytes` to be a reading from the last *completed*
collection rather than from now.

The native buffer is written one byte per page before sampling. Without that, `malloc` maps it
lazily, no counter sees it, and the run measures nothing.

### `zip-corruption` — OPEN-7

Sweeps three deterministic corruption models — single-bit flip, byte inversion, and a 512-byte
zero burst — over two corpora, and buckets each variant by what the guarded walk reports:

- **Sweep A**, every offset of `spec/fixtures/PARSE/report-locations-truncate/input.xlsx`. ZIP
  structure is in scope, so this is the unconditional distribution: what one damaged byte
  anywhere in a real workbook does.
- **Sweep B**, only the compressed payload of each Deflate entry of a synthetic workbook built
  in-process. This is the conditional distribution: given that the damage landed inside a deflate
  stream, how the walk classifies it.

Offsets are strided so no model exceeds 6,000 variants; every table prints the stride it used.
There is no randomness anywhere — a variant is a pure function of (corpus, model, offset), so two
runs give identical tables.

The bucket for a part that inflates to its declared length and holds something else is what FS-12
**OPEN-14** was about. The probe opens parts without a report, so it counts them; a conversion names
each of them (W8015, FS-12 §3.1 step 8, RE-1920).

One bucket needs explaining. The probe has to **string-match** `"undecodable Deflate"` in a
W8008 fault's message arguments to tell a damaged entry from a genuinely unsupported ZIP
feature. That was not a shortcut — it was the finding, and it is why the case now has its own
W8014 row. Re-run against a build from before that change to see it.

## 3. The container leg (cgroup v2)

`Environment.WorkingSet` is RSS on Linux, which is *not* the number a cgroup charges. Measuring
the gap needs a real memory-capped container, so the project declares `win-x64;linux-x64` in
`RuntimeIdentifiers` and the linux leg runs the same IL under a limit:

```
dotnet publish tools/fs12-probe -c Release -r linux-x64 --self-contained false -o /tmp/fs12-probe
docker run --rm --memory=1g --memory-swap=1g -v /tmp/fs12-probe:/probe:ro \
  mcr.microsoft.com/dotnet/runtime:10.0 dotnet /probe/fs12-probe.dll memory
```

`--memory-swap` must equal `--memory`; without it the container can swap and `memory.current`
stops being the number that decides whether the process survives. The cgroup columns read `—`
outside a container, which is the correct result rather than a failure.

## 4. Rules this tool is deliberately outside

Both verbs do something the engine may not, which is the reason they live in `tools/` and why
the code says so at each site:

- `memory` reads `System.Diagnostics.Process`, banned in `src/` by RENDLIO001. It is here to
  cross-check `Environment.WorkingSet` against `Process.WorkingSet64` — establishing that the
  member the engine *can* call reads the counter OPEN-1 named, rather than asserting it.
- `zip-corruption` writes archives with `System.IO.Compression.ZipArchive`, which FS-12 §3.1
  forbids on the engine's **read** path. Writing a corpus is not reading a container.

What still holds here exactly as in `src/`: **no network, no clock, no randomness.** Every number
this tool prints is a function of its inputs and the host it ran on, and the host is printed in
the first table.
