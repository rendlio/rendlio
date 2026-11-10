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

- `<input>`: path to `.xlsx`/`.xlsm`, or `-` for stdin (bytes buffered to a guarded temp file, FS-12 limits apply — the file's name and location are **OPEN-17**).
- `-o, --output <path>`: output path, or `-` for stdout (single-document formats only). Extension does not infer format; `--format` does (default `pdf`).

| Option | Values / default | Semantics |
|---|---|---|
| `--format` | `pdf` (default) \| `pdfa` \| `png` | `pdfa` = PDF/A-2b (FS-07 §PDF/A). `png` = one file per page |
| `--pages` | `all` (default) \| `1-5,8` | Page selection after pagination |
| `--sheets` | all-with-print-content (default) \| `"Summary,Data"` | Sheet filter by name (exact, case-sensitive); unknown name → exit 3 |
| `--dpi` | `96` … `600`, default `150` | PNG only |
| `--png-pattern` | default `{stem}-{page}.png` | `{stem}`, `{page}`, `{pages}` tokens; required when `-o -` with multi-page PNG (then invalid → exit 3) — see OPEN-9 |
| `--title` | text; default = the input file name's stem | PDF Title metadata (FS-07 §9). Omitted when the input is stdin and no `--title` is given; FS-07 OPEN-4 owns whether that stays the fallback |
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

### 7.1 Canonical options form — `canonicalizedOptionsJson`

One definition, two consumers: the `options` object of the FS-09 §2 report envelope, and the byte string FS-07 §8.2 hashes with the input bytes to derive a `--deterministic` document ID. They are the **same value** — a report and a document ID that disagreed about what a run's options were would make the report useless as that document's provenance record.

**Membership is decided per option row, once, here — never per run.** The key set is therefore fixed: every form carries every key, so two reports are diffable and a missing key is a defect rather than a default. Every row of §2 and §7 enters with its effective value (precedence flag > env > default, defaults included) except these three closed classes:

1. **Stream endpoints** — `<input>` and `-o`/`--output`. Excluded because the Fixtures-table `CLI/stdin-stdout` row requires a piped run and a file-based run of the same bytes and options to canonicalize *identically*; a path in the form would make them differ by construction.
2. **Diagnostic destinations** — `--report`, `--emit-ir`. Additional artifacts of a run, never inputs to it, and paths besides.
3. **Presentation** — `--quiet`, `--verbose`, `--log-json`, `NO_COLOR`. **Excluded — ruling recorded here rather than left to each implementer.** How a run narrates itself on stderr cannot change the document it writes, and including these would let `--quiet` move the FS-07 §8.2 document ID of a `--deterministic` run: the same conversion would produce two different PDFs depending on how loudly it was asked to report itself.

**One qualification on *effective value*, and `--title` is its only instance.** Where a §2 row's default is *derived from* a value class 1 excludes, the row carries the **request** — what the command line asked for, `null` when it asked for nothing — and not the resolved default. Read the other way, "effective value" would let an excluded value back in through its own default: `--title`'s default is the input file name's stem, so echoing the resolved Title would put a path fragment into the FS-07 §8.2 document ID and give `invoice.xlsx` and a byte-identical copy called `invoice-final.xlsx` two different ids — the one outcome class 1 exists to prevent. Membership is untouched: the row enters, as every row does. What is qualified is only which of the two values it carries, and the `--title` row below says which. Resolved as ~~OPEN-8~~.

An option that is inert for the run's format still enters — `--dpi` under `--format pdf`, `--deterministic` under `--format png`. Membership is a property of the row, not of the value; the alternative is a key set that varies per run, which defeats the point.

The `RENDLIO_MAX_*` rows of the FS-12 §5 registry **other than** `RENDLIO_TIMEOUT` and `RENDLIO_MAX_MEMORY` (which have §2 flags and enter through them) do **not** enter. FS-12 §5 is the single source of truth for those values, and a ceiling becomes observable only by firing — at which point it appears in `warnings` under its own W80xx code, with its limit named. `RENDLIO_SANDBOX` does enter, as `sandbox`: it is not a ceiling but a mode, and it changes which options are honoured at all (FS-12 §16).

| §2 / §7 surface | key | value |
|---|---|---|
| `--format` | `format` | `"pdf"` \| `"pdfa"` \| `"png"` |
| `--pages` | `pages` | `"all"`, or the §2 selection re-rendered ascending and de-duplicated: tokens `N` or `A-B`, comma-joined, no spaces. Re-rendered from the **set** of pages the selection names and not from the tokens it was typed with, so consecutive pages collapse into one `A-B` token and a single page is written `N`: `4,1-2,2` and `1-2,4` are one selection and canonicalize to `1-2,4`. Two spellings of one selection that echoed differently would give the same run two FS-07 §8.2 document IDs, which is the failure this form exists to prevent |
| `--sheets` | `sheets` | `null` for the default (all sheets with print content), else the names as given, as an array of strings |
| `--dpi` | `dpi` | integer |
| `--png-pattern` | `pngPattern` | string |
| `--title` | `title` | string — the text `--title` carried, or `null` when the flag was not passed. **Not** the Title the document ends up with. FS-07 §9's default for that field is the input file name's stem, and `<input>` is excluded from this form by class 1 — whose reason, that a piped run and a file-based run of the same bytes and options canonicalize *identically*, reaches a value derived from the path exactly as it reaches the path. So this row echoes what the command line asked the Title to be; what the Title came out as is FS-07 §9's contract and the document's own metadata. This is the instance the *effective value* qualification above names, and ~~OPEN-8~~ settles the rest of that collision |
| `--culture` | `culture` | string — the BCP-47 tag as resolved |
| `--fonts-dir`, `RENDLIO_FONTS_DIR` | `fontsDirs` | array of strings in FS-06 §1 resolution order; `[]` when none |
| `--use-system-fonts` | `useSystemFonts` | boolean |
| `--recalculate` | `recalculate` | `"off"` \| `"strict-v1"` |
| `--reference-date` | `referenceDate` | string, `yyyy-MM-dd`. §2's `default = today UTC` is resolved **by the host, before the form is built** — engine code may not read a clock (FS-00 §3 R4), so the effective date has to arrive as a value. `null` therefore means only "the host has not resolved it"; in the report of a completed conversion it is a defect, because that run certainly used a reference date |
| `--deterministic` | `deterministic` | boolean |
| `--timeout` | `timeoutSeconds` | integer seconds |
| `--max-memory`, `RENDLIO_MAX_MEMORY` | `maxMemoryBytes` | integer **bytes**, or `null` when no cap is in force. Bytes and not the flag's megabytes because `RENDLIO_MAX_MEMORY` is a byte count (FS-12 §5) and megabytes cannot carry it without rounding, which an echo of *effective* values may not do. The row's default is OPEN-3's; this table fixes the key and the value shape only |
| `RENDLIO_SANDBOX` | `sandbox` | boolean |

A row added to §2 is a row added to this table, in the same edit. Before first public release that is an ordinary change; from first public release it moves the `--deterministic` document ID of an unchanged command line, so it is governed by §9.

**Form.** One JSON object with no nested objects — two rows are arrays of strings and nothing else nests — so key order is a single comparison rather than a tree walk.

1. Keys are this table's, **ordinal-ascending**. Not row order: ordinal is what the FS-09 report serializer already applies to this object, and one rule is what keeps the report's `options` block and the hashed byte string the same value.
2. Strings carry exactly the escaping the FS-09 §2 report form applies — the two name the same JSON encoder, so they cannot differ. That set is the JSON minimum, the HTML-sensitive characters the playground's renderer needs escaped (FS-16), and every non-ASCII character as `\uXXXX`. It is **pinned by test** rather than restated here: a byte string that a document ID is derived from may not rest on an unasserted framework default, and a sheet name or a font directory is exactly the value that carries one of those characters.
3. Numbers are decimal integers: no sign on positives, no leading zeros, no fraction, no exponent. No value in the table is fractional.
4. Booleans are `true` / `false`. "Not in force" is `null`, written explicitly — a key is never omitted.
5. **Culture-free throughout.** Numbers and dates are formatted with the invariant culture and ASCII digits; nothing is case-folded, and every comparison is ordinal. Two runs of identical bytes and options on hosts with different `CurrentCulture` produce identical bytes (FS-00 §3 R4).
6. The **byte form** — what FS-07 §8.2 hashes — is that object serialized with **no insignificant whitespace** (no spaces, no newlines, no trailing newline) as UTF-8 **without** a BOM. A report's `options` block is the same object rendered by the FS-09 §2 report form instead, so the two differ in indentation and in nothing else.

For `rendlio sheets convert book.xlsm -o book.pdf --format pdfa --deterministic --reference-date 2026-08-19 --max-memory 512 --report report.json --quiet`:

```json
{"culture":"en-US","deterministic":true,"dpi":150,"fontsDirs":[],"format":"pdfa","licenseMode":"evaluation","maxMemoryBytes":536870912,"pages":"all","pngPattern":"{stem}-{page}.png","recalculate":"off","referenceDate":"2026-08-19","sandbox":false,"sheets":null,"timeoutSeconds":300,"title":null,"useSystemFonts":false}
```

Both paths, the report destination and `--quiet` are absent — the three exclusion classes, visible in one line.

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

`CLI` is not one of the thirteen registry areas FS-00 §7 fixes, and `gen-features validate`
rejects a fixture directory that is not one (REG013). These fixtures therefore live under **the
area of the feature that registers them**, one-for-one as **`CLI/<name>` → `<AREA>/cli-<name>`** —
the precedent FS-09 OPEN-4 set when its own table named a `REPORT/` area, and its `REPORT/` rows
became `PARSE/report-*`. For the three features this module registers under `F-PARSE-*` that is
`PARSE/cli-*`; `F-PNG-cli-pages` is a `PNG` feature, so its fixture is `PNG/cli-pages`. The names
below are this contract's; the directories are the registry's. Whether a fourteenth area for
cross-cutting engine behaviour is worth having is FS-09 OPEN-4's open half and belongs to the
FS-00 owner.

| fixture | directory | exercises | key assertions |
|---|---|---|---|
| CLI/exitcodes-ladder | `spec/fixtures/PARSE/cli-exitcodes-ladder` | one input per exit code 0–4 | exact codes; partial-output deletion on 4 |
| CLI/stdin-stdout | `spec/fixtures/PARSE/cli-stdin-stdout` | piped bytes both directions; the two runs are given the same options, and "same options" **includes an explicit `--title`** (~~OPEN-8~~) | byte-identical to file-based run (deterministic mode) — the whole file, DocInfo included. The explicit Title is what makes that reachable and is not decoration: FS-07 §9 gives a file run the input's stem and a piped run nothing, so two runs that leave the Title to its default differ in that one field by construction, on every input |
| CLI/options-echo | `spec/fixtures/PARSE/cli-options-echo` | many flags set | `report.options` canonical echo matches |
| CLI/deterministic | `spec/fixtures/PARSE/cli-deterministic` | `--deterministic`, `--timeout`, `--max-memory`, `--report`, `--emit-ir` | `deterministic` reaches the §7.1 echo; two `--deterministic` runs are byte-identical and the `/ID` is FS-07 §8.2's digest; `--emit-ir` output is canonical and `IrValidator`-clean; an unparseable limit value is exit 3 and never a clamp (FS-12 §5); a flag beats its `RENDLIO_*` variable |
| CLI/spec-snapshot | `spec/fixtures/PARSE/cli-spec-snapshot` | cli-spec.json | snapshot equality |
| CLI/pages | `spec/fixtures/PNG/cli-pages` | `--pages`, `--sheets`, `--dpi`, `--png-pattern` on a multi-sheet workbook | selection and naming as typed; a refused value is exit 3 with the value named and never a clamp |

## Traceability

URS PKG-01/02/07, ENG-12/13/33/34/50, COM-10..12, PLAY-01 (worker runs this exact CLI).

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| OPEN-1 | `--sheets` matching: exact-only vs glob | Ask the first early users at M3; exact-only until then |
| OPEN-2 | Windows console Unicode summary details | Test on Windows Terminal + legacy conhost during M1 hardening. Implemented meanwhile: §6's two forms both exist, and which one a run uses is **measured rather than assumed**. A redirected stderr always takes the ASCII fallback — a pipe negotiates no encoding, and RE-281 measured a published apphost writing redirected stderr in the Windows console's OEM code page, where `→` and `·` reach the reader as `U+FFFD`; that also keeps the standing rule that every byte this binary prints is ASCII, which is asserted on the spawned binary's raw stderr. Only an attached console is asked the second question, and it is asked by round-tripping all five of §6's glyphs through the encoding stderr is actually written in, so a code page that carries some of them (437 has `→` and `·` and neither `✘` nor `⚠`) is not mistaken for one that carries the set. The discovery task is unchanged and is what settles whether the two named consoles answer that round trip the way this reading expects |
| OPEN-3 | `--max-memory`'s default. §2's table above prints `1024` MB; FS-12 §5 — which calls itself the single source of truth for every quantitative limit — gives the row `unset (no cap)`, and FS-14 §Options agrees (`MaxMemoryMb`, `int?`, default `null`). Two of the three say a conversion is uncapped unless someone asks for a cap, and that is what the engine implements (`ResourceLimits.Defaults.MaxMemoryBytes` is `null`), so today the CLI table is the outlier rather than the contract | Decide whether the CLI should differ from the library at all. Measure the working set of the corpus's largest workbooks through the convert path once it exists: if a 1 GB default would refuse real documents it is not a default, it is a trap, and §2's cell becomes `unset (no cap)`. If it would not, the argument for a safe default on the *command line* — where nobody has read FS-12 — is real, and then §5's Default column has to say "unset; 1024 MB when invoked through the CLI" and FS-14 has to say why the library differs. Either way one table changes: a normative contract cannot print a default the engine does not apply |
| OPEN-4 | §3's banner is `Rendlio Sheets <semver> (<release-date>, <commit>)`, but §3 does not say what the commit component reads when the build carries no source-control stamp. A build from an exported archive, or one where the SDK's source-control targets did not run, sets no `SourceRevisionId`, so there is no `+<sha>` suffix on `AssemblyInformationalVersion` to read back | Settle with the `version` command's own work whether the component is dropped, printed as a fixed token, or made a build-time failure for release artifacts only (`release.yml` builds from a checkout and always has a sha, so only local and archive builds are affected). Implemented meanwhile: the literal `unknown`, on the release-date stamp's precedent — an unstamped build prints a stated placeholder (`1970-01-01` there) rather than a shorter banner, so the banner's shape is one thing on every build |
| OPEN-5 | §2 marks exactly one option repeatable (`--fonts-dir`) and states no rule for any other row passed twice — `--format pdf --format png`, `--dpi 150 --dpi 300`. Last-wins, first-wins and "exit 3, the two values disagree" are all defensible, and each of §2's remaining rows would otherwise answer it separately | One ruling for the whole table, taken with the first child that gives a value-bearing row its semantics; ask an early user only if the scripting cases disagree. Until then the parser **records every occurrence and collapses none**, so no behaviour depends on the answer and nothing has to be un-decided later. Note that whichever way it goes, it is visible in the §7.1 echo — a collapsed value is what the report says the run used |
| OPEN-6 | **Which stream §3's informational commands write to.** §1 is a blanket rule — "All human/diagnostic text → stderr. stdout carries only document bytes when `-o -`" — and §3 states no exception, so `version`, `fonts list` and the `version --json` variant all go to stderr. For the two human tables that is uncontroversial. For `--json` it is the opposite of what every comparable CLI does and of what a script expects: `rendlio sheets version --json \| jq .version` reads nothing today, because the object is on the stream a script redirects away. The counter-argument is exactly §1's own: a rule with one stated exception has one exception, and `--json` output is not document bytes | Decide with the first consumer that actually parses it — the docs-site build (FS-17), the release pipeline, or a user's CI — and take one ruling for every `--json` surface at once rather than per command, since `diagnose --report -` already puts machine-readable JSON on stderr under §2's own row and would have to move with it. If it moves, §1 gains a second exception and the exit-code contract is untouched, so it is a minor change before first public release and a §9 change after. Implemented meanwhile: **stderr**, matching §1's blanket rule, the stub CLI's behaviour and the CLI-conformance suite's standing assertion 3 |
| OPEN-7 | **§3's `fonts list` line under-determines two things.** (a) It writes `fonts list [--fonts-dir …]` and then asks the table to name a `bundled/user/system` source — but FS-06 §1 step 2 admits the platform's fonts only behind `--use-system-fonts`, so with `--fonts-dir` as the only option `system` is a word §3 prints and the command can never produce. Either the command takes `--use-system-fonts` too, or it enumerates the platform set unconditionally (defensible: listing fonts renders nothing, so the determinism argument that makes step 2 opt-in for a *conversion* does not reach it, and §3's stated purpose is support — "run it and paste the output"). (b) The `path` column has no value for a bundled face: FS-06 §2's eight faces are embedded resources, not files | Settle (a) with the first support thread that turns on a missing system font — the question is empirical, not architectural. Settle (b) with FS-06's owner, whose §2 may want to state a distribution path for the bundled set (`/usr/share/rendlio/…` already exists for the licence texts). Implemented meanwhile: (a) the command takes `--fonts-dir` **and** `--use-system-fonts`, the narrower reading, which makes §3's third source reachable without enumerating machine state nobody asked for; (b) the column carries the manifest resource name, which is what identifies a bundled face inside the binary. A face FS-06 §1's fsType gate excludes is listed and marked rather than omitted — §3's support purpose makes silence about a file the user can see the one unusable answer |
| ~~OPEN-8~~ **RESOLVED** (RE-762) | `--title`'s default is FS-07 §9's — the input file name's stem — and that made two of this contract's own rules collide. §7.1 admits every §2 row "with its effective value (defaults included)", but the effective value of this row is derived from `<input>`, which class 1 excludes precisely so that a piped run and a file-based run of the same bytes and options canonicalize identically. The collision was **not** created by the echo and did not go away by keeping the stem out of it: the Fixtures table's `CLI/stdin-stdout` row wants those two runs byte-identical, and FS-07 §9 gives the file-based one `Title = <stem>` and the piped one no Title at all, so the two PDFs differ whatever this form says | **Resolved on the first of the three candidates this row listed: the fixture's "same options" includes an explicit `--title`, and the Fixtures row now says so.** It is the only one of the three that was not available when the row was written — until RE-666 published the flag, a piped run had no way to carry a Title at all, which is why the row deferred to the front that implements `CLI/stdin-stdout`; that front is still unwritten, and the thing it was being waited on for has already happened. The branch costs nothing normative: FS-07 §9 keeps its stem default, §7.1 keeps echoing the request, class 1 keeps excluding paths, and what narrows is one fixture whose natural reading was *unsatisfiable* rather than unsatisfied. **The other two are rejected on the record.** Moving FS-07 §9's default off the file name is FS-07 OPEN-4's question, and answering it from here would settle another front's open row from outside it — the stem is also the useful default for a file input, which is nearly every input. Narrowing the byte-identity claim to the document body would weaken the strongest promise this product makes, and weaken it silently: `CLI/deterministic` above and FS-07's `PDF/deterministic-double-run` both claim the whole file, §9 governs the claim from first public release, and a determinism guarantee that quietly stops covering DocInfo is one a user finds in a diff. What the resolution leaves behind is written where it applies rather than here — §7.1's *effective value* qualification, the Fixtures row, FS-07 §9's Title row and FS-07 OPEN-4. **What this does not resolve is FS-07 OPEN-4**: what a stdin run that asked for no Title should get is still open, and the fixture gives both runs a Title precisely so that this row does not have to answer it |
| OPEN-9 | §2 says two things about `-o -` under `--format png` that do not compose. The `-o` bullet admits `-` "single-document formats only", and the `--format` row makes `png` "one file per page" — which reads as: PNG to stdout is a usage error, full stop. The `--png-pattern` row instead says the pattern is "required when `-o -` with multi-page PNG", which presumes `-o -` **is** admitted for PNG and only needs a naming rule, and leaves unsaid where those files would then be written | One ruling, taken with the front that can paginate — the page count is what the second reading turns on, and no build before it can even reach the case. Ask an early user if the scripting cases disagree: "one page to stdout" is a real pipeline shape and "N files plus a stream" is not. Implemented meanwhile: `--format png` with `-o -` is refused, exit 3, naming both halves. It is the conservative branch — it never writes a file the user did not ask for and never puts a second PNG on a stream carrying the first — and reversing it later widens the surface rather than breaking a promise |
| OPEN-10 | §2 makes `--pages` "page selection after pagination" and says nothing about a selection naming a page the document does not have: `--pages 9` on a three-page workbook. Refusing it, rendering the intersection with a warning, and rendering the intersection silently are all defensible, and the last one is only defensible because `--pages 1-1000` is how a script says "everything" | Decide with the front that paginates, which is the first build that can observe the case at all; it is a two-line rule and a warning code, and the code has to come from FS-09's table rather than be invented here. Note that "render the intersection" needs the FS-09 entry to exist before it can be taken, because a page the user asked for and did not get is a deviation and FS-00 §3 R2 records those at the moment of decision. Implemented meanwhile: nothing — this tree has no pagination, so `--pages` is validated for syntax only and the case is unreachable rather than answered wrongly |
| OPEN-11 | **`--report -` and `--log-json` both claim stderr, and §2 does not compose them.** The `--report` row sends the FS-09 JSON to stderr on `-`; the `--log-json` row makes stderr "NDJSON events", one JSON record per line. An FS-09 §2 report is an indented multi-line object, so writing one into that stream breaks every line of it for a consumer reading a record at a time — and §2 says nothing about framing the report as a single record, about exempting it from the framing, or about refusing the pair. Note that §7.1 cannot settle it either: it excludes both rows from the canonical options form, `--report` under class 2 and `--log-json` under class 3, so nothing about a run's identity turns on the answer | Decide with the first consumer that reads both — the playground worker is the one §2 names for `--log-json`, and it sets `--report` to a **path** (§2's own row: "Playground always sets it"), so the case may have no real consumer at all. If one appears, the choice is between one framed record (`{"event":"report","report":{…}}`, which keeps the stream parseable and costs the report its own indentation) and emitting it unframed after the last event (which keeps FS-09 §2's form and makes the stream two formats). Implemented meanwhile: the combination is **refused, exit 3**, naming both halves — FS-10 OPEN-9's branch for the same shape of collision, and for the same reason. Refusing writes nothing, a report interleaved into an event stream a worker is parsing cannot be taken back, and admitting the pair later widens the surface rather than breaking a promise (§9). `--report <path>` with `--log-json` is untouched, which is the combination §2 actually calls for |
| ~~OPEN-12~~ | **Withdrawn.** The option it asked about no longer exists. | — |
| OPEN-13 | **`--log-json` names a consumer and no schema.** §2's row is four words — "stderr as NDJSON events (for the playground worker)" — and states no event kinds, no field names and no ordering; §6, which the stream replaces, spells a *human* block that has no machine form. So a worker and this binary could each be exactly right about §2 and still not compose. Note the framing question is settled next door (OPEN-11) and this one is not: that row decides what may share the stream, this row decides what is on it | Settle with the playground worker when it actually parses the stream — it is the consumer §2 names, it is in this repo, and a schema agreed against a real reader is worth more than one ratified against none. Then the event set belongs in §2 or a §2.1 beside it, and from first public release it is governed by §9 like every other row. Implemented meanwhile: five kinds, each field a value the FS-09 report already carries under the report's own key spelling, so the stream says nothing the report does not (FS-09 §7) and every later field is additive. `start` (`engine`, `version`, `command`) once the router has a command to name; `feature` per FS-09 §2 entry whose status is `approximated` or `unsupported` (`id`, `status`, `count`, `locationsTruncated`, `locations`, `detail?`); `warning` per §2 warning (`code`, `severity`, `message`, `location?`); `result` last (`mode`, `status`, `exitCode`, `pages`, `totalMs`, `output?`, `report?`); and `message` (`text`) for any line written as prose — which is what makes §2's claim about *stderr* rather than about the summary hold through a refusal. `locations` and `location` carry the §2 **location object** (`sheet?`, `ref?`, `objectId?`, null components omitted exactly as the report's serializer omits them) and **not** the `sheet!ref` display string the §6 human line prints: that rendering drops which component each value was, so `{sheet:"Summary", ref:"B7"}` and `{sheet:"Summary", objectId:"B7"}` would reach a parser identically and a sheet named `Q1!Q2` would re-parse to the wrong location. It is also the one field a later ruling could not have made additive — widening a string to an object is a type change. The one field that is **not** the report's is `result.output`, which echoes the `-o` token verbatim, so `-o -` emits `"-"` where the human headline prints `<stdout>`: the report carries no destination at all, and a worker correlating this event with the command line it built needs the token it passed rather than a word chosen to read on a terminal. A run that never reached a report emits no `result`, because FS-09 §1 gives a report to conversions and a refusal is not one. Every record is one line, keys are ordinal within a kind, and non-ASCII is escaped `\uXXXX` — so the stream survives the Windows OEM code page that RE-281 measured, losslessly, where the human summary beside it folds |
| OPEN-14 | **§6 states what `--quiet` suppresses and §2 states nothing about what `--verbose` adds, and §3 does not give `diagnose` either flag.** Three gaps in one row because one ruling closes them. (a) §2's cell is "stderr verbosity; `--quiet` still prints errors" and §6 adds "`--quiet` suppresses all but errors" — neither says whether the exit line survives, and it is the line carrying the verdict. (b) `--verbose` gets "more detail" and no statement of which detail; the one-screen form drops three things (findings past a cap, a detail past its first sentence, every location but the first), and "more" could mean any of them. (c) §6 opens "end of every convert/**diagnose**" and then states a `--quiet` rule, but §3's option list for `diagnose` is `[--report <path\|->] [--culture …]` — so the sentence reaches a command whose grammar has no such flag. (d) **§6's block enumerates three line kinds and none of them is `rendered`** — its example is a conversion's, and FS-09 §3 records `rendered` entries "only in diagnose mode", so the one mode that can carry them is the one mode §6 never illustrates. A `diagnose` whose whole stated purpose is "report what a workbook contains" (§3, URS ENG-12) therefore either prints what it found and handled, or prints only the gaps and leaves that to the JSON — and §6 says neither | Settle (a) and (b) with the first user or CI script that reads the output in anger — they are ergonomics, not contracts, and no report byte or exit code turns on either (§7.1 exclusion class 3, FS-09 §4's "severity is not an input to this ladder"). Settle (c) with §3's owner as a grammar question rather than a §6 one: either §3's list gains the three presentation rows, or §6's sentence is narrowed to the command whose table carries them. Implemented meanwhile: (a) `--quiet` prints the `error`-severity warnings and the exit line and nothing else — a run reduced to complete silence would leave a script with nothing to log beside the code it already read, and §2's "still prints errors" is written as a floor rather than a ceiling. Two consequences of reading it that way are stated rather than left to a reader: those error lines are **uncapped**, because the one-screen cap's tail (`+ N more …`) is not itself an error and a capped quiet run would print one line past the promise *by dropping errors*, which are the one thing the flag was asked to keep; and `--log-json` **outranks** `--quiet` and does not filter the event set, because `--quiet` is a rule about §6's block and under `--log-json` that block is not printed at all — filtering to match would give the flag a second, unstated meaning and hand the worker a truncated stream on an argument it does not control; (b) `--verbose` lifts the one-screen cap, prints each entry's whole detail, and prints every location the report retained with a trailing ellipsis when FS-09 §6 truncated them — the three things the one-screen form drops, and nothing invented beside them; (c) the three flags stay `convert`'s, per §3's own list, and a `diagnose` renders the default block — the narrower reading, and the one that does not widen a grammar §3 states exactly; (d) a `diagnose` **does** print its `rendered` entries, after the two gap kinds and before the fonts line, under a marker that is deliberately not one of §6's five (`✓`, ASCII `ok`) — the wider reading here, because the narrower one costs `diagnose` the half of its answer §3 and ENG-12 make its purpose, where an extra line kind on the one mode §6 never illustrates costs a `convert` nothing. A `convert` prints none, and that is enforced by the mode rather than by the report happening to carry none, so §6's "no features-rendered line in convert mode" holds even against a stage that recorded one in error. If §6 gains a diagnose block, this marker and this position are what it has to either ratify or replace |
| OPEN-15 | **§7 calls `RENDLIO_FONTS_DIR` a path-list and nothing says what separates the paths.** Neither this section nor FS-06 §1 step 1 — the step that scans the directories — names a separator, and the two obvious candidates are not interchangeable: `:` cannot express a Windows path, because `C:\fonts` splits into `C` and `\fonts`, and `;` is not what a POSIX host's tooling composes. Taking the host's own `PATH` separator instead makes one variable mean two things on two machines, which §7.1 then echoes as two different `fontsDirs` arrays and FS-07 §8.2 hashes into two document IDs | Settle with the first user who sets the variable: what their CI writes is the answer, and it is one line of this section. Ask FS-06's owner at the same time whether step 1 would rather have a spelling with no separator in it at all — an indexed `RENDLIO_FONTS_DIR_1`, `_2` — which is the shape that cannot be got wrong on either platform. Implemented meanwhile: `Path.PathSeparator`, the host's own, with empty entries dropped (`CliEnvironment.PathList`). It is the separator every other path-list a shell hands a process already uses, and it is the only branch that can express both platforms' paths. The determinism cost is bounded rather than absent: the entries are absolute paths, so a variable that resolves to the same directories on two platforms did not exist before this ruling either |
| OPEN-16 | **§7 states a precedence for its variables and no parse discipline for them.** FS-12 §5 states one — base-10 ASCII digits, invariant culture, strictly greater than zero, within the row's type; **unset or set to the empty string is not an override**; an unparseable value is a usage error, exit 3, and values are never clamped, rounded or partially honoured — but that paragraph quantifies over an override in the *limits registry*, and three of §7's variables are not rows of it (`RENDLIO_FONTS_DIR`, `RENDLIO_CULTURE`, `RENDLIO_RECALCULATE`). Two halves are open: whether the empty string means "unset" for those three as well, and whether a value the variable's §2 row does not admit is exit 3 or a silent fall back to the default | The second half is nearly forced already — FS-00 §3 R2 forbids the silent fall back, and FS-11 §3.8 makes a bad `--recalculate` value exit 3 in the same sentence that gives the row its variable — so what is left is the first, and it is a platform fact rather than a preference: on Windows an unset variable and an empty one are indistinguishable, which is the reason §5 gives for its own carve-out. Settle with this module's owner whether §7 restates §5's paragraph or cites it; either way one document changes and no behaviour does. Implemented meanwhile: §5's rule applied verbatim to every §7 variable — empty is unset (`CliEnvironment.Value`), and a value its §2 row does not admit is exit 3 naming the variable and the value, refused even when a flag would have overridden it, exactly as `ResourceLimits.FromEnvironment` already refuses an unreadable `RENDLIO_TIMEOUT` under `--timeout` |
| OPEN-17 | **Neither §2 nor FS-12 §10 names the guarded temp file §2's `-` stages its bytes into.** FS-12 §10.1's fixed `.rendlio-partial` suffix is the *output* protocol's — that file is a document waiting to be promoted onto a final path, and a run that found one beside an output deletes it as a leftover — so it cannot be reused for an input that is promoted onto nothing. Two things are unstated: where the file goes and what it is called, which decides whether two conversions can collide; and what a run that breaches the FS-12 §5 size ceiling reports as `input.sizeBytes` / `input.sha256`, given that the bytes past the ceiling are deliberately never read and so cannot be counted or hashed | Settle the name with the first host that runs more than one conversion per process — the FS-14 library at M4 or the M5 sidecar, where "one standard input per process" stops being the granularity that matters. Settle the reported identity with FS-09's owner, whose §2 `input` block is the shape that would have to carry "at least": a size that under-reports is a defect if a consumer may read it as the input's total, and no defect at all if the run's `resource-limit` verdict is what a consumer reads. Implemented meanwhile: the name is `rendlio-stdin-<pid>.rendlio-input` in the OS temp directory — fixed rather than random (FS-00 §9 forbids randomness in `src/Rendlio.*`, and a name nobody can predict is a name nobody can clean up after a crash, which is §10.1's own reason for a fixed suffix), and carrying the process id because a wholly fixed name would let two `rendlio` processes piped in parallel by one build script interleave their inputs into one file. Per-process is the right granularity and not merely a safe one: a process has exactly one standard input, so two concurrent piped conversions inside one process are reading the same stream and are already incoherent. And the identity block describes the **staged** bytes — the ceiling plus one — which is what the run actually took in; reading the rest to report an honest total is what the guard exists to avoid. `spec/fixtures/PARSE/cli-stdin-stdout` states both halves. |
