# FS-10 — CLI Contract

**Status:** normative contract. The CLI is the M2 product (URS PKG-01/PKG-07); the Docker image only packages it (PKG-02); the sidecar wraps it (PKG-04). Everything here is a compatibility promise from first public release.
**Traceability:** URS PKG-01, PKG-02, PKG-07, ENG-13, ENG-33, ENG-34, ENG-50, COM-10..12.

## 1. Invocation & distribution

- Binary/command name: `rendlio`. Distributed as: .NET global tool `Rendlio.Sheets.Tool` (M2), self-contained archives per RID (M2), Docker `ghcr.io/rendlio/sheets` (M2).
- `rendlio sheets <command> [arguments] [options]`. Commands: `convert`, `diagnose`, `fonts`, `version`. Unknown command → usage on stderr, exit 3.
- The `sheets` product segment is **reserved now and required in the documented grammar**: this binary serves one product (Rendlio Sheets), and no multi-product dispatcher plumbing is built until a sibling engine ships. `rendlio --version` stays valid top-level.
- In the container the ENTRYPOINT is the bare `rendlio` binary, so the product segment is typed the same way it is for the dotnet tool: `docker run ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf` — one grammar everywhere (ops DOCKER-REGISTRY-DECISION.md §6.4, Option A).
- All human/diagnostic text → **stderr**. **stdout** carries only document bytes when `-o -`. Report JSON goes to the `--report` path (or stderr summary only).

## 2. `rendlio sheets convert`

```
rendlio sheets convert <input> -o <output> [options]
```

- `<input>`: path to `.xlsx`/`.xlsm`, or `-` for stdin (bytes buffered to a guarded temp file, FS-12 limits apply).
- `-o, --output <path>`: output path, or `-` for stdout (single-document formats only). Extension does not infer format; `--format` does (default `pdf`).

| Option | Values / default | Semantics |
|---|---|---|
| `--format` | `pdf` (default) \| `pdfa` \| `png` | `pdfa` = PDF/A-2b (FS-07 §PDF/A). `png` = one file per page |
| `--pages` | `all` (default) \| `1-5,8` | Page selection after pagination |
| `--sheets` | all-with-print-content (default) \| `"Summary,Data"` | Sheet filter by name (exact, case-sensitive); unknown name → exit 3 |
| `--dpi` | `96` … `600`, default `150` | PNG only |
| `--png-pattern` | default `{stem}-{page}.png` | `{stem}`, `{page}`, `{pages}` tokens; required when `-o -` with multi-page PNG (then invalid → exit 3) |
| `--culture` | BCP-47 tag, default `en-US` | FS-02 locale for separators/month names when the format lacks an explicit `[$-LCID]` |
| `--fonts-dir` | path, repeatable | Prepends user font directories (FS-06 resolution order) |
| `--use-system-fonts` | flag, default **off** | Adds OS fonts to resolution (off by default for determinism — FS-06) |
| `--recalculate` | `off` (default) \| `strict-v1` | FS-11. `strict-v1` before M4/gate → exit 3 "not available in this build" |
| `--reference-date` | ISO date, default = today UTC | Anchors timePeriod CF (FS-04); use for reproducible runs |
| `--deterministic` | flag | ENG-33: fixed PDF dates (2000-01-01T00:00:00Z), doc ID = SHA-256(input bytes ‖ canonical options), stable subset tags |
| `--timeout` | seconds, default `300` | FS-12; on hit: partial outputs deleted, exit 4 |
| `--max-memory` | MB, default `1024` — **disputed, see OPEN-3** | FS-12 soft cap via checkpoints |
| `--report` | path or `-` (stderr) | Writes FS-09 JSON. Playground always sets it; humans usually rely on the stderr summary |
| `--emit-ir` | path | Canonical IR JSON (FS-08 §8), diagnostic |
| `--quiet` / `--verbose` | flags | stderr verbosity; `--quiet` still prints errors |
| `--log-json` | flag | stderr as NDJSON events (for the playground worker) |

Examples (documented verbatim in quickstart):

```
rendlio sheets convert report.xlsx -o report.pdf
rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json
cat in.xlsx | rendlio sheets convert - -o - > out.pdf
rendlio sheets convert big.xlsx -o pages/ --format png --dpi 200 --png-pattern "p{page}.png"
docker run ghcr.io/rendlio/sheets sheets convert report.xlsx -o report.pdf
```

## 3. Other commands

- `rendlio sheets diagnose <input> [--report <path|->] [--culture …]` — FS-09 diagnose mode; never writes documents; never exposes cell contents (ENG-12). Default prints the human summary + writes no file unless `--report`.
- `rendlio sheets fonts list [--fonts-dir …]` — resolved font table: family → source (bundled/user/system), path, metric-substitute mapping. Supports support ("run `rendlio sheets fonts list` and paste the output").
- `rendlio sheets version` — `Rendlio Sheets <semver> (<release-date>, <commit>)` + `irVersion` + `reportSchemaVersion`; `--json` variant. `rendlio --version` prints the same banner line top-level.

## 4. Exit codes (normative, = URS ENG-13)

| Code | Meaning | Contract |
|---|---|---|
| 0 | clean | No warnings, nothing approximated/unsupported |
| 1 | rendered with warnings | Output written; report has warnings/approximated |
| 2 | unsupported content | Output written (one exception: a `--recalculate=strict-v1` refusal produces no document — scripts using strict-v1 must check `result.status`); report lists `unsupported` entries |
| 3 | invalid input / invalid usage | No output. Message says exactly what and the remedy |
| 4 | resource limit | Partial outputs **deleted**; message names the limit and the override env/flag |
| 5 | internal error | Bug. Message asks to file an issue with `--verbose` log; never silently swallowed |

Scripting contract: `exit <= 2` ⇒ the document exists and is complete per the report (strict-v1 refusal excepted, see the exit-2 row); CI users typically treat `<=1` as pass, `2` as review.

## 5. (Withdrawn)

This section number is kept so the sections after it keep their numbers. Every conversion runs the same way; the CLI reads no configuration beyond the options and variables this document names.

## 6. stderr human summary (end of every convert/diagnose)

The summary derives only from the report content of the current mode (FS-09 §3: convert-mode reports carry deviations only — `rendered` entries exist solely in diagnose mode, so no "features rendered" line is printed):

```
Rendlio Sheets 0.3.1 → invoice.pdf (7 pages, 262 ms)
  ~ 1 approximated: timePeriod conditional format (evaluated at 2026-08-19)
  ✘ 2 unsupported: stacked bar chart — Summary!chart2 (see report)
  ⚠ fonts: 'Aptos Narrow' missing → 'Carlito' substituted (layout may shift)
  exit 2 · full report: report.json · docs: rendlio.com/docs/report
```

Plain ASCII fallback when the console lacks Unicode. `--quiet` suppresses all but errors.

## 7. Environment variables

`RENDLIO_FONTS_DIR` (path-list), `RENDLIO_CULTURE`, `RENDLIO_RECALCULATE` (FS-11 §3.8), `RENDLIO_TIMEOUT`, `RENDLIO_MAX_MEMORY`, all `RENDLIO_MAX_*` limit overrides (FS-12 table), `RENDLIO_SANDBOX=1` (playground hardening, FS-12/FS-16), `NO_COLOR`. Precedence: flag > env > default. The effective values are echoed into `report.options`. Unrecognised `RENDLIO_*` names are ignored (FS-00 §2).

## 8. Machine-readable CLI spec

The build emits `cli-spec.json` (commands, flags, types, defaults, help text) as an artifact; the docs site renders the CLI reference from it (FS-17) — single source of truth, no hand-maintained flag docs. Snapshot-tested so accidental flag changes fail CI.

The spec carries a `family` block, which is where the product-segment grammar is recorded — the site's generated CLI pages render every command and example under `family.commandPrefix`, so this file and not the prose is the authority for what a user types (ops FS-17 §8.2 as amended 2026-10-07):

```json
{
  "schemaVersion": 1,
  "binary": "rendlio",
  "family": { "product": "sheets", "commandPrefix": "rendlio sheets" },
  "version": "1.2.0"
}
```

`binary` stays `rendlio` — it names the executable, not the command a user types. Docker variants render as `docker run ghcr.io/rendlio/sheets sheets <verb> …`, because the container ENTRYPOINT is that same bare binary (ops DOCKER-REGISTRY-DECISION.md §6.4, Option A).

## 9. Stability promise

From first public release: flags are never repurposed; removals go through one minor version of deprecation warnings; exit-code meanings never change; report/IR schema versioning per FS-09/FS-08.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PARSE-cli-convert | convert command end-to-end | M1 |
| F-PARSE-cli-stdin-stdout | stdin/stdout streaming via the `-` argument | M1 |
| F-PNG-cli-pages | page selection & PNG patterns | M1 |

## Warning codes

None owned here (surfaces other modules' codes).

## Fixtures

| fixture | exercises | key assertions |
|---|---|---|
| CLI/exitcodes-ladder | one input per exit code 0–4 | exact codes; partial-output deletion on 4 |
| CLI/stdin-stdout | piped bytes both directions | byte-identical to file-based run (deterministic mode) |
| CLI/options-echo | many flags set | `report.options` canonical echo matches |
| CLI/spec-snapshot | cli-spec.json | snapshot equality |

## Traceability

URS PKG-01/02/07, ENG-12/13/33/34/50, COM-10..12, PLAY-01 (worker runs this exact CLI).

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| OPEN-1 | `--sheets` matching: exact-only vs glob | Ask the first early users at M3; exact-only until then |
| OPEN-2 | Windows console Unicode summary details | Test on Windows Terminal + legacy conhost during M1 hardening |
| OPEN-3 | `--max-memory`'s default. §2's table above prints `1024` MB; FS-12 §5 — which calls itself the single source of truth for every quantitative limit — gives the row `unset (no cap)`, and FS-14 §Options agrees (`MaxMemoryMb`, `int?`, default `null`). Two of the three say a conversion is uncapped unless someone asks for a cap, and that is what the engine implements (`ResourceLimits.Defaults.MaxMemoryBytes` is `null`), so today the CLI table is the outlier rather than the contract | Decide whether the CLI should differ from the library at all. Measure the working set of the corpus's largest workbooks through the convert path once it exists: if a 1 GB default would refuse real documents it is not a default, it is a trap, and §2's cell becomes `unset (no cap)`. If it would not, the argument for a safe default on the *command line* — where nobody has read FS-12 — is real, and then §5's Default column has to say "unset; 1024 MB when invoked through the CLI" and FS-14 has to say why the library differs. Either way one table changes: a normative contract cannot print a default the engine does not apply |
