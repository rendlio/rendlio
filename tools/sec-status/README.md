# `tools/sec-status` — the weekly security status (FS-12 §14.6)

Emits `security-status.json`: how much of FS-12's own feature area is backed by a committed
fixture, and how many fuzz crashes are open and how old the oldest is. **The Friday scoreboard
copies this document; it never recomputes any of it.** Every field is derived from files in the
checkout, so a scoreboard row is reproducible from a commit hash.

Produced in CI by `.github/workflows/security-status.yml` (Fridays 06:00 UTC, and on demand).
Operations, including how a crash gets into the ledger: the unpublished fuzzing-ops note.

## Invocation

```
sec-status --now <ISO-8601 instant> [--out <file>] [--repo-root <dir>]
```

| Option | |
|---|---|
| `--now` | **Required.** The instant the ages are measured against, and the document's `generatedUtc`. Must carry a `Z` or a `±hh:mm` offset — see below. |
| `--out` | Where to write. Without it the document goes to stdout; with it, stdout gets a one-line summary for the CI log. |
| `--repo-root` | Otherwise the nearest ancestor of the working directory holding `spec/features.yaml`. |

```bash
dotnet run --project tools/sec-status -- --now "$(date -u +%Y-%m-%dT%H:%M:%SZ)" --out artifacts/security-status.json
```

**`--now` is required rather than defaulted to `UtcNow`.** This tool reads no clock — the same
discipline `src/Rendlio.*` is held to by RENDLIO002 and `tools/gen-features` keeps voluntarily. The
consequences are worth the one extra argument: the same commit at the same instant always produces
byte-identical output, a past artifact can be re-derived, and the tests assert the document rather
than a moving target.

**An *instant*, not a wall-clock reading.** `2026-08-21T00:00:00Z` and `2026-08-21T02:00:00+02:00`
are accepted and mean the same moment; `2026-08-21T00:00:00`, `2026-10-03T00:00` and `2026-10-03`
are **refused** with exit 3. A spelling with no designator is a valid ISO-8601 *local* date-time and
is not a point in time — .NET would resolve it against `TimeZoneInfo.Local`, which would make the
host a third input to a tool that documents two, and hand the same commit two different artifacts.
The same rule applies to every ledger timestamp (`SEC012`).

Refusing rather than assuming UTC is deliberate. Assuming would also remove the host dependency, but
it would silently bless the mistake this is most likely to meet: a filer typing their own local time
into a field called `discoveredUtc`, under a 24-hour deadline, whose value then mis-ages an FS-12
§14.5 clock by their offset. A refusal can only ask which moment they meant.

| Exit | |
|---|---|
| 0 | The document was produced. **Including when a crash is open** — see below. |
| 1 | The ledger parsed but says something impossible (`SEC003`–`SEC013`). No document is written. |
| 2 | `spec/fuzz-crashes.json` could not be read or is not JSON (`SEC001`, `SEC002`). |
| 3 | Usage error. |
| 4 | Unforeseen; the stack trace goes to stderr. |

**An open crash is a status, not a tool failure.** Exit 0 with `releaseBlocked: true` is the correct
outcome for a repository with a filed, tracked crash; FS-12 §14.5's release block is enforced by the
release checklist reading that field, not by this process's exit code. Failing here would make the
weekly job red for doing its job, and the signal would be ignored within a month.

## What it emits

```json
{
  "schemaVersion": 1,
  "generatedUtc": "2026-08-21T06:00:00Z",
  "secFixtures": {
    "features": 11, "covered": 4, "uncovered": 7, "missing": 0,
    "rows": [ { "id": "F-SEC-limits", "milestone": "M1", "state": "covered", "fixtures": ["SEC/deep-xml"] } ]
  },
  "fuzzCrashes": {
    "open": 0, "fixed": 0,
    "oldestOpenAgeHours": null, "oldestOpenId": null,
    "filingOverdue": [], "assessmentOverdue": [],
    "regressionInputs": 0
  },
  "releaseBlocked": false
}
```

- **`secFixtures`** — the `F-SEC-*` entries of `spec/features.yaml`, read with the feature
  registry's own loader (`tools/gen-features`) rather than a second yaml parser that could
  disagree with it. A row is `covered` when it names fixtures and all of them exist, `missing`
  when it names one that does not, `uncovered` when it names none. `missing` is counted apart
  because it is the worse of the two failures: the registry claims coverage nobody wrote, which
  reads as coverage in every other view.
- **`fuzzCrashes`** — `spec/fuzz-crashes.json`, counted and aged. `oldestOpenAgeHours` is floored,
  not rounded (an SLA is not met early by a rounding rule), and is `null` rather than `0` when
  nothing is open, so "no crashes" cannot be misread as "one, found this second".
  `filingOverdue` / `assessmentOverdue` are the FS-12 §14.5 clocks — 24 h and 48 h from
  `discoveredUtc` — listing the crashes with nothing recorded against them.
- **`releaseBlocked`** — `open > 0`. FS-12 §14.5 in one boolean, for a release checklist to read.
- **`regressionInputs`** — files under `spec/fuzz-corpus/<Target>/`, i.e. crashes whose bytes are
  committed and replayed on every PR.

Newlines are LF and there is exactly one trailing newline, on every platform: `System.Text.Json`'s
indented writer takes its line ending from the host, and an artifact whose bytes differ between a
Windows developer's run and CI's is one nobody can diff.

## Ledger validation

The tool refuses to emit a document from a ledger it cannot trust — undercounting open crashes is
the one failure mode that would be invisible in the output.

| Code | |
|---|---|
| `SEC001` / `SEC002` | The ledger is unreadable, or is not JSON |
| `SEC003` | Unknown `schemaVersion` |
| `SEC004` / `SEC005` | A row with no id; two rows with the same id |
| `SEC006` | A target that is not one of `spec/fuzz-seeds/<Target>/` — a crash nobody can replay is not filed |
| `SEC007` | A `state` other than `open` or `fixed` |
| `SEC008` | `fixed` with no `fixedUtc` or no `repro` |
| `SEC009` | A `repro` that is not committed, or is not a repo-relative path inside the tree (a rooted path or one bearing `..`) |
| `SEC010` / `SEC011` | No `summary`; no `discoveredUtc` |
| `SEC012` | A timestamp that is not an ISO-8601 instant — unparseable, or carrying no `Z`/`±hh:mm` designator |
| `SEC013` | `filedUtc` / `assessedUtc` / `fixedUtc` before `discoveredUtc` |
| `SEC014` | `open` carrying a `fixedUtc` — a `state` somebody forgot to move |
| `SEC015` | An `assessedUtc` with no `filedUtc` — the §14.5 clocks are ordered |

The known-target list is read from the seed directories rather than from a list here, so this tool
needs no dependency on the harness: every live target has a seed directory (asserted by
`tests/Rendlio.Fuzz.Tests`), and only a live target can crash.

## Tests

`tools/sec-status.Tests` runs on every PR. Temp repo trees for the behaviour, plus
`RealRepositoryTests`, which runs the tool against *this* repository — the invocation the weekly
workflow gates on, so a committed ledger this tool rejects fails on a PR rather than on a Friday.

## Deliberately not in the document

Fuzz-target coverage — which FS-12 §14.1 targets are live and which are `pending` — is real
security status, but it is not what the scoreboard was specified to copy (FS-12 §14.6), and adding
it would make this tool parse the FS as well. It is asserted instead by
`tests/Rendlio.Fuzz.Tests` on every PR and surfaced by the nightly job's per-target
`::warning::`. Extend here if the scoreboard grows a column for it.
