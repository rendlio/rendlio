# `tools/cli-spec` — the FS-10 §8 machine-readable CLI spec, written beside the binary

FS-10 §8: the build emits `cli-spec.json` — commands, flags, types, defaults, help text — as an
artifact; the docs site renders the CLI reference from it (ops FS-17 §8.2), and a snapshot test
makes an accidental flag change fail CI. This tool is the part of that sentence that writes a file.

The **rendering** is not here. `Rendlio.Cli.CliSpec` renders the document from `CliGrammar`'s
tables — the same rows the parser reads and the usage block prints — so the spec, the parser and
the help text are one model. This project references `Rendlio.Cli`, calls that renderer, and puts
the bytes where they are asked for. It adds nothing to them: no timestamp, no host detail, no
second serializer.

## Why a tool and not a flag

FS-10 §1's grammar is closed: five commands, and `rendlio --version` as the one invocation valid
without the product segment. A flag that printed the spec would be a sixth, and the grammar is
pinned against FS-10 by `CliGrammarContractTests`. The spec is therefore the *build's* artifact,
as §8 says, and a build needs a process that can load `Rendlio.Cli.dll` to render it — this one.

It cannot be a target of `Rendlio.Cli`'s own build either: the process rendering the spec has to
reference `Rendlio.Cli`, and a project `Rendlio.Cli` referenced could not reference it back. So
the `EmitCliSpec` target lives in this project file, runs after this project's `Build`, and writes
into the referenced `Rendlio.Cli`'s output directory — which `dotnet build rendlio.sln`,
`dotnet build tools/cli-spec` and every build of `tests/Rendlio.Cli.Tests` (it references this
project for exactly this) all reach:

```
src/Rendlio.Cli/bin/<Configuration>/net10.0/cli-spec.json
```

A bare `dotnet build src/Rendlio.Cli` does not run the target, and `dotnet clean` of either project
leaves an existing file where it is. Neither matters to the verdict: `CliSpecSnapshotTests` in
`tests/Rendlio.Cli.Tests` holds the emitted file against what the grammar renders and against the
committed snapshot, and building that test project rebuilds this one.

## Invocation

```
cli-spec write <path>   write this build's cli-spec.json at <path>, only when the bytes differ
cli-spec check <path>   compare <path> with what this build generates for the file's own version
```

| exit | meaning |
|---|---|
| 0 | written, already current, or matching |
| 1 | `check`: the file differs — stderr names the first differing line and quotes FS-10 §9 |
| 2 | the file could not be read, or carries no string `version` |
| 3 | usage |
| 4 | internal error; the stack trace is on stderr |

`check` renders with the **file's** `version`, not the build's. The snapshot pins the surface —
every command, argument, option, environment variable and exit code — and `version` is the one
value that is the build's rather than the grammar's: a release build stamps the tag's number
(`-p:Version`), and a check that compared the number would red every release for describing
itself correctly. `CliSpecSnapshotTests` applies the same rule.

## The snapshot, and how it is regenerated

The committed snapshot is `spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json` (FS-10's Fixtures
table calls it `CLI/spec-snapshot`; the directory follows the `CLI/<name>` → `PARSE/cli-<name>`
mapping that table records). Regenerating it is a deliberate, reviewed act:

```bash
dotnet run --project tools/cli-spec -- write spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json
```

Before running it, read FS-10 §9 — "From first public release: flags are never repurposed;
removals go through one minor version of deprecation warnings; exit-code meanings never change;
report/IR schema versioning per FS-09/FS-08." — and amend FS-10 §2 first: `CliGrammarContractTests`
holds the grammar against that section, so a row the FS does not define fails before the snapshot
does. The diff of the snapshot is the review artefact; whoever reviews the change reads it as the
list of promises the change makes or breaks.

## Determinism

The bytes are a pure function of the grammar and the version string: LF line endings on every
host, two-space indentation, a final newline, UTF-8 without a BOM, ASCII throughout. Nothing in
them comes from the clock, the environment, a path or the host culture, and `SOURCE_DATE_EPOCH`
does not reach them — the release date is the release-date stamp in `Directory.Build.props` and is not in this file. Debug and
Release render identically, as do Windows and the Linux CI runner; the linux-gate `engine` leg is
where the second half of that is measured.
