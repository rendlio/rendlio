# private-inputs — identifying a set of files that may never be committed

A dev-time instrument. It ships nothing, it is never referenced from `src/`, and no gate converts a
workbook with it. It answers one question about a directory of private inputs:

> Is this directory the set that was registered, or does it merely look like it?

FS-13 §1.1 keeps the corpus out of git and §1.6 keeps the confidential tier out of every public
artefact, so the workbooks a local acceptance run measures are on one machine and nowhere else. A
set that is only on disk is a set nothing can identify once the disk copy moves — and a *copy* of
one, staged into a temporary directory for a single measurement, is worse: nothing protects it and
nothing can tell its loss apart from the loss of the originals. That is not hypothetical. It is
RE-1206, whose battery was reported lost when a `%TEMP%` copy was swept and whose originals were
sitting, unhashed and unregistered, where the repository convention says they should be.

The register this feeds, with the sets, their locations and their digests, is the maintainer's and is
kept outside this repository. Its first rule is worth repeating here: a temporary directory is never
a registered location.

## 1. The manifest, and the one number that comes back

A **manifest** is one line per file, ordinal by name, closed by LF:

```
<sha256>  <length>  <name>
```

Two spaces between the columns, lower-case hex, decimal byte length — `sha256sum`'s format with a
length column added. The file this is written to is JSON, and carries the same lines as an array
plus the count, the byte total and the digest; the *text* above is what the digest is taken over.

**Ordinal by name, and that word is load-bearing.** The order of the lines decides the digest, so it
has to be an order every box agrees on. PowerShell's own `Sort-Object -CaseSensitive` is *culture*-aware
— it puts `a.bin` before `B.bin` where an ordinal sort puts `B.bin` first — so the sort is done in
.NET, over `StringComparer.Ordinal`, and the self-test's control set contains a name that moves
between the two orders. The same comparer is why two names differing only in case stay two entries:
a PowerShell hashtable is case-insensitive by default and would merge them on a case-sensitive
filesystem.

The **set digest** is the SHA-256 of that text, as UTF-8 with no BOM. It names no file and states no
size, so a published record may carry it; and because it covers every name, length and hash in the
set, a directory that reproduces it is that set exactly.

**Nothing here reads a clock, a machine name or a random number.** Writing a manifest twice over an
unchanged set gives the same bytes and the same digest. That is what makes a digest quotable in a
record — a timestamped manifest would re-identify nothing.

**Re-deriving a digest without this script.** The `-SelfTest` set is four files holding `delta\n`,
`alpha\n`, `beta\n` and `gamma\n`:

```
673953e0ad7fc53247f4feadc2c2d4506396840d1f8796526f48d47333ac7652  6  Delta.bin
b6a98d9ce9a2d9149288fa3df42d377c3e42737afdcdaf714e33c0a100b51060  6  alpha.bin
f2c82decdd7181cf98945929a62598db7e6b477e11f6e0eb0ae97020eff151ad  5  beta.bin
ae9a6306a205417afddd14316cc1d0d5e04a98f1be10865dce643925ee070ce2  6  gamma.bin
```

`sha256sum` over those four lines gives
`22ee1ec78871dc9d65b5ab55e68ffcfa3e4a141d7e1db8918e73f51fb499539e`, which is the constant the script
holds itself to. `Delta.bin` leads because the order is ordinal; any culture-aware sort puts it
third, and the constant moves. Every registered digest is re-derivable the same way, by hand, from a
manifest — the registered 2026-11-27 set's was, with `sha256sum` over its manifest's own 36 lines —
so the recipe is checkable and not a property of this script.

## 2. Running it

```powershell
pwsh -File tools/private-inputs/private-inputs.ps1 -Write  -Path <dir> [-Manifest <file>] [-Force]
pwsh -File tools/private-inputs/private-inputs.ps1 -Verify -Path <dir> [-Manifest <file>] [-ExpectedDigest <hex>]
pwsh -File tools/private-inputs/private-inputs.ps1 -Digest -Path <dir>
pwsh -File tools/private-inputs/private-inputs.ps1 -SelfTest
```

| Exit | Meaning |
| --- | --- |
| 0 | The manifest was written, or the copy on disk is the recorded set. |
| 1 | A difference was found — every one is named — or the self-test failed. |
| 2 | The invocation or the input could not be used: no `-Path`, no such directory, a subdirectory inside the set, a manifest that will not parse, two modes at once. **Never a verdict about the bytes.** |

`-Verify` reports three kinds of difference and one about the whole set:

- `changed` — same name, different bytes. A file edited to the *same length* is the case a size-only
  check cannot see, and the self-test covers exactly that case.
- `missing` — in the manifest, not on disk.
- `extra` — on disk, not in the manifest. A set is its whole directory: a file dropped in beside it
  is a different set, because a later reader cannot tell which files the measurement used.
- `digest` — the set digest is not the one `-ExpectedDigest` supplied. Given a manifest as well, this
  line never appears alone; on its own it means the copy differs from the register in a way the
  manifest you passed does not see, which is the case where the manifest itself is suspect.

## 3. Where a manifest goes, and why not here

Into the store — `docs/CORPUS-INTAKE.md`, `legal/` — and never into this repository. FS-13
§1.3 rule 4 makes the store's `legal/` tree the place file identities may be written, and FS-13 §1.6
is why they may not be written anywhere public: confidential files may appear "only as counts inside
aggregate percentages, never per-file rows".

Not beside the set either, when the set is the thing at risk: a sweep that takes the directory takes
a manifest sitting in it, and a manifest inside the set changes the set it describes — which is why
`-Write`'s default path is a **sibling** of the set directory rather than a file within it, and why
the registered manifest is in the store instead.

The default is `<parent>/<leaf>.manifest.json`. Pass `-Manifest` for anywhere else, which the
registered sets do.

## 4. What runs on every build, and what only a registered set can answer

`-SelfTest` needs no input, no build, no corpus and no network. It stages four files of known
bytes, and checks: the recorded digest is reproduced; the manifest counts and totals them; an
untouched set verifies clean; a file edited to the same length is reported as `changed` and moves the
digest; a removed file is `missing`; an added one is `extra`; the set verifies clean again once each
mutation is undone; and a subdirectory in the set is refused rather than skipped.
`tests/Rendlio.Harness.Cli.Tests/PrivateInputsRecordTests.cs` runs it, so that control runs on every
build rather than when somebody remembers.

The control exercises the two functions that read a directory; it never reaches the mode dispatch, so
on its own it says nothing about §2's exit codes.
`tests/Rendlio.Harness.Cli.Tests/PrivateInputsToolTests.cs` does: it drives `-Write`, `-Verify` and
`-Digest` as a real run — a child `pwsh`, over sets the suite stages from bytes it writes itself —
and every test in it asserts the code that came back, each unusable input held to `2` and, in the
same breath, *not* `1`. `-SelfTest`'s own exit code is asserted where it is run, so all four modes'
codes are held by a build rather than by somebody's command.

What none of that covers is every question about a *registered* set: whether the copy on this box is
still the set that was recorded is a read of files no CI machine has, and the answer changes when
nothing in this repository does. `-Verify` with `-ExpectedDigest` is the command that answers it, on
the machine that holds the set.
