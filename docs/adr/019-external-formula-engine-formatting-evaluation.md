# ADR-019 — Formualizer is the external formula engine for conditional-formatting evaluation

**Status:** accepted · 2026-11-28 · Decider: Dimitrie Vatra (operator) · `spec/dependency-policy.json`
`nativeComponents`, `tools/licence-gate` §11
**Context:** FS-11 §1 (design constraints — no own engine; tokenise for detection only; never mix
fresh and stale), FS-11 §3.2 (print closure, defined names, structural limits), FS-11 §3.4
(excluded-by-design functions), FS-11 §3.5 (frozen clock, timezone and seed), FS-11 §4
(`IRecalcEngine` and `EngineValue`), FS-11 §5 (native integration, the `rendlio-recalc-shim` C ABI
sketch, isolation), FS-11 OPEN-1 (wire format), FS-04 §5.1 (`cellIs` operand re-anchoring),
FS-00 §5 (licence policy; widening the allow-list needs its own ADR), FS-12 §15 (supply chain),
ADR-002 (cached values first; recalculation only via external permissive engines; Formualizer
primary, IronCalc fallback), ADR-003 (.NET core; Rust consumed as pre-built native libraries).
Evidence: the unpublished discovery note RE-1153-engine-spike and the prototype beside it.
Tracker: RE-1172, under the RE-1153 programme.

**Accepted by RE-1175, on RE-1172's evidence and without amending it.** RE-1172 produced the
measurements and deliberately left the document at `proposed`; this acceptance adds the four things
a draft did not have to carry — the pin with the licence texts read at it, the whole transitive
crate tree, the isolation argument, and the cross-RID build decision — closes `OPEN-E`, and turns
the attestation into a gate rather than a paragraph (`§What holds this to the tree`).

**What is still not acted on.** No engine code exists, no `PackageReference` was added, nothing was
written into `src/`, and `spec/dependency-policy.json`'s `nativeComponents` register is `[]`: the
crate tree below is the tree a build **will** resolve, measured in a container, and the shim crate
that resolves it does not exist yet. The register's occupant lands with the shim, in the commit that
first checks in a `Cargo.lock` — and the gate is already watching for exactly that file, so it
cannot land unattested (DEP017).

**Amended 2026-12-03 (RE-1310) — the register clause above is spent, and the reason this document
gives twice for fixing decision 10's path was written from expectation and measured false.**
`d9d93c1ad` (RE-1182) checked in `native/rendlio-recalc-shim/Cargo.toml` and its `Cargo.lock` and
brought the `nativeComponents` entry `rendlio-recalc-shim` with them, exactly as DEP017 obliged, so
the register is no longer `[]` and the `cargo`-ecosystem agreement below — the one assertion that
was vacuous over an empty register rather than strongest over it — is live.
What the paragraph above did not price is the cost of declaring the ecosystem ahead of the crate.
Decision 10 and §What holds this to the tree both argued that a `cargo` ecosystem aimed at a
directory nothing creates is *silent* — indistinguishable from an upstream that has not moved. It is
not: for as long as that directory was absent it was a hard failure of the updater's own job, every
week. `Dependabot Updates` cargo runs 34705911273 (2026-11-28), 34806208138 (2026-11-29 04:28Z) and
34895955352 (2026-11-29 20:57Z) all finished `completed/failure` with
`/native/rendlio-recalc-shim/Cargo.toml not found`; 35009332902 (2026-12-02 18:44Z), the first run
after the crate landed, finished `completed/success`. Both sentences are corrected below and both
conclusions stand, because the weekly red is no substitute for the assertion: `Dependabot Updates`
is GitHub's own dynamic job, none of the workflows under `.github/workflows/`, and no gate and no
test in this repository reads its conclusion — so from inside the tree a watched crate tree and an
unwatched one still look identical. The comment above the `cargo` row in `.github/dependabot.yml`
carries the full record, including what the absent directory cost while the row waited for it.

## Decision

1. **Formualizer** — the crates `formualizer-eval` 0.9.3, `formualizer-parse` 3.1.2 and
   `formualizer-common` 3.1.2, reached through `formualizer-workbook` 0.9.3 — is the external
   formula engine for RE-1153's conditional-formatting evaluation. **IronCalc is not the fallback
   for this scope**; it is disqualified on evidence, not deferred. ADR-002 named it as the fallback for
   the cells as well; since 2026-12-30 they are calculated with Formualizer (RE-1918, FS-11 §3), by the
   same shim and the same evaluator.

2. **Every dependency is taken with `default-features = false`, and that is normative rather than
   stylistic.** `formualizer-workbook`'s default feature set is
   `["json", "csv", "system-clock", "xlsx-recalc"]`, and it reaches `zlib-rs` — licence `Zlib`,
   **not** on `spec/dependency-policy.json`'s allow-list — by two routes at once:
   `xlsx-recalc → calamine → zip 8.6 → flate2 → zlib-rs`, and its own
   `zip 7.2 → flate2 → zlib-rs`. With the four defaults off there are **zero** non-allow-listed
   crates in the tree on all four RIDs. The allow-list is not widened. Any future change that
   re-enables one of those features is a licence-policy change and needs its own ADR under
   FS-00 §5.

3. **`system-clock` stays off** so that `DeterministicMode::Enabled { timestamp_utc, timezone }` is
   the only clock the engine has. FS-11 §3.5's frozen parameters stop being defence-in-depth and
   become the single source.

4. **The shim owns what the engine does not do, or does differently from the FS.**
   - FS-04 §5.1 re-anchoring, as an AST walk over `formualizer-parse`'s public `ReferenceType`
     nodes — never a text rewrite (FS-11 §1 constraint 1). The engine's own offset path is
     `pub(crate)` **and** returns `#REF!` where FS-04 §5.1 wraps modulo 1,048,576 / 16,384.
   - All three of FS-11 §3.2's structural limits. The parser enforces only nesting, and at 72
     rather than 64.
   - Normalising `LiteralValue::Int` to `f64` at the ABI boundary: FS-11 §4's `EngineValue` has one
     numeric kind and the engine returns two.
   - **What a rule's formula means** (amended 2026-12-29 and 2026-12-30, RE-1896; FS-11 §2.7 (b) states it, measured
     in Excel over 701 rules). A defined name is a formula read from the cell that asks, so the shim
     writes its tree in where the rule names it and registers no name with the engine: a name kept as
     one value was wrong for every reader but one. A rule is an array formula, so the shim turns the
     parsed tree into one that says it cell by cell. And where the engine answers a comparison, an `&`,
     `TEXT`, `INDEX`, `AND`, `INT` and a few others otherwise than Excel, the shim names a corrected
     function in the tree. It asks the engine one call at a time and answers those between two questions;
     through the engine, which copies every cell of a range for each call, they took several times as long.
   - **Some answers the shim gives itself** (same amendment), over the values in the engine's cells,
     because the engine's own cannot be put right from outside: `SUM` and `AVERAGE`, which it adds in an
     order of its own, so that a column that balances comes out as another number than Excel's; `COUNTIF`,
     `COUNTIFS`, `SUMIF` and `SUMIFS`, whose criteria it reads otherwise in more than ten ways; the place
     `MATCH`, `VLOOKUP` and `HLOOKUP` find, for which it wants the cells in order; `RANK`; and the adding
     in `SUMPRODUCT`, which takes truth values and texts for numbers and arguments of different sizes. The
     engine multiplies.

   - **The cells** (amended 2026-12-30, RE-1918; FS-11 §3). The shim holds the values of the workbook, puts
     its formulas in order, says what an ordinary formula means as the array formula with the same answer,
     and puts them to the engine one after the other. More functions needed an answer of the shim's own than
     for rules, because a cell shows 15 digits and a rule only yes or no: loans, whole powers, angles,
     spreads, `PERCENTILE`, `YEARFRAC` and the others in `functions.rs`, `SUBTOTAL` and `AGGREGATE`, which
     have to know what stands in the cells they pass over, and `TEXT`, which is asked of the .NET side.

   **Where the line to an engine of our own runs** (ADR-002). The engine parses, resolves every reference,
   holds the cells and evaluates every expression. The shim changes what is asked, and answers in the
   engine's place only for a function the engine has and was measured to answer otherwise than Excel. A
   function the engine does not have, and a question neither can answer in Excel's sense, is refused by
   name (FS-11 §2.7 (c) row 1, §3.3).

5. **The C ABI wire format is a columnar buffer, not UTF-8 JSON** — FS-11 OPEN-1 answered. Three
   planes (a kind byte, an `f64` little-endian word, a pooled UTF-8 string plane with `u32`
   offsets) plus a sparse address plane. On a 200,000-cell values snapshot: 2,755,507 bytes against
   JSON's 3,893,657 (**1.41× smaller**) and a 9–17 ms round trip against JSON's 623–742 ms
   (**36–82× faster**, and ~2,100× on the read alone). FlatBuffers was not measured and is not
   proposed: it would add a dependency and a schema compiler to answer a question a 200-line
   hand-rolled codec already answers.

6. **`spec/recalc-profile-v1.yaml`'s `engine:` field reads `formualizer`** when this scope
   publishes a profile, and `engineVersion` pins an exact version rather than a range.

7. **The pin is `v0.9.3`, tag object `72771cee2b2ed4751f593a8b090faa754511762e`, and Rendlio takes
   the MIT branch of the dual licence** — the option, the reason and the fetched texts are
   §The pin. A bump is a re-run of the spike's probes and an edit to this ADR, never a version
   change on its own (`OPEN-F`, answered there).

8. **Cross-RID: per-OS runner jobs, not a cross-linking toolchain.** `release.yml` stops being a
   single Ubuntu job for the native step. §Cross-RID build has the measurement, the two
   alternatives and what each costs; the shim child owns the workflow edit.

9. **The crate tree is attested in `spec/dependency-policy.json`, not in this document alone.**
   §What holds this to the tree names the register, the two committed inputs the gate reads and the
   codes that fire. This ADR is the `evidence` those rows point at.

10. **The shim's crate sources live at `native/rendlio-recalc-shim/`**, so its lock is
    `native/rendlio-recalc-shim/Cargo.lock` and its licence snapshot
    `native/rendlio-recalc-shim/cargo-licences.json`. FS-11 §5.3 fixes where the *built* library
    ships (`runtimes/<rid>/native/`) and says nothing about its sources, which left the one path
    three separate things have to agree on unwritten: the register's `cargoLock`, the `cargo`
    ecosystem's `directory:` in `.github/dependabot.yml`, and wherever the shim child puts the
    crate. Fixing it here is what stops Dependabot from reading as configured while watching a
    directory nothing ever creates — which is not the harmless case this sentence first claimed it
    was: it reds the updater's own job once a week, where nothing in this repository is looking (run
    34895955352; the 2026-12-03 amendment note at the head of this document has the measurement).
    The agreement is asserted, not trusted: see §What holds this to the tree.

## Why Formualizer

Both candidates evaluate all 66 expressions of RE-1153's inventory to the correct value, so
function coverage decides nothing. Four items decide it, and the first one on its own is enough.

### Item 3 is the decision

The scope is: *evaluate conditional-formatting rule expressions against the workbook's **cached**
values, recalculating nothing.* FS-11 §1 constraint 2 bans mixing fresh and stale values "in all
modes, forever".

Formualizer offers `Interpreter::new_with_cell(engine, sheet, cell).evaluate_ast(&ast)` — public,
takes a parsed AST and an origin cell, returns a typed value, writes nothing. Measured: after an
ad-hoc evaluation the model is byte-identical and the target cell still has no formula.

IronCalc's equivalent entry points — `evaluate_node_in_context`, `evaluate_formula`,
`evaluate_node_with_reference`, `evaluate_cell` — are all `pub(crate)`. The only public route is to
write the text into a cell and call `Model::evaluate()`, which clears every cached value and
re-evaluates every cell in the workbook. Measured: staging a formula cell at 30, changing one of
its precedents, then asking **one unrelated question** left that cell reading 31. The first CF rule
evaluated would silently recalculate the whole workbook, which is the exact state FS-11 §1
constraint 2 exists to make unreachable.

Two independent failures ride along. `CellValue` is `{ Number, String, Boolean, None }` with no
error kind, so `=1/0` and `=IF(TRUE,"#DIV/0!",1)` both return the string `#DIV/0!` and cannot be
told apart — FS-04 §5.1 needs to know an operand is an error, and FS-11 §4 asks for a typed
result. And because evaluation requires a cell write, `=ROW()` and `=COLUMN()` inside a rule answer
for the scratch cell rather than the formatted one; both are in this scope's inventory and both
appear in real Gantt templates.

### Items 4, 5 and 10

| | Formualizer | IronCalc |
|---|---|---|
| Re-anchoring | AST walk over public `ReferenceType` nodes; FS-04 §5.1's wrap reproduced exactly (`A1` at Δ(−2,−2) → row 1048575, col 16383) | public relocation API produces **formula text** and returns `=#REF!` for the same case |
| RNG | `rand` with `small_rng` only, `getrandom` not reachable from `rand`; `RAND()` returns the same double on every call | `rand` with `default, getrandom, std_rng`; `RAND()`, `RANDBETWEEN()` and `RANDARRAY()` all differ call to call, with no seam to seed them |
| Clock | `DeterministicMode` on `EvalConfig`, ordinary public API, per-engine | `mock_time`, a cargo feature the crate documents as a test hook, over a process-wide `thread_local!` |
| Environment | `INFO` is not registered | `INFO("system")` returns `linux` — a live host read whose value differs by RID |
| Structural limits | parser caps nesting at 72; length and argument count unenforced | none enforced, and a 9,002-character formula **overflows the stack and aborts the process** |

IronCalc's last row is the one that would matter operationally: an in-process native library that
aborts takes the Rendlio CLI with it — no output, no compat report, none of FS-11 §3.7's exit
codes. The input that triggers it is a legal `.xlsx` with one long formula, which puts it squarely
inside FS-12's threat model.

### Licence

Both pass. The measurement is over the crates that **link**, per RID, not over the resolve graph —
a distinction that matters here, because `r-efi` (`MIT OR Apache-2.0 OR LGPL-2.1-or-later`) is in
Formualizer's resolve graph and in none of the four linked trees.

| Scope | linux-x64 | win-x64 | linux-arm64 | osx-arm64 | Non-allow-listed |
|---|---|---|---|---|---|
| Formualizer, `default-features = false` | 99 | 97 | 99 | 100 | **0** |
| IronCalc, `features = ["mock_time"]` | 45 | 44 | 45 | 46 | **0** |
| Formualizer, default features (contrast) | 142 | 142 | 139 | 140 | 1 — `zlib-rs 0.6.7`, `Zlib` |

No GPL-family, CC-BY-SA, BUSL or SSPL string appears anywhere in either shipping tree, so this item
separates the two candidates on **one** point only, and it is not a licence: **IronCalc ships no
`LICENSE*` file in its published crates**, and `LICENSE-APACHE` is a 404 in its repo at `v0.8.3`, so
its declared `MIT OR Apache-2.0` is satisfiable on one branch while the manifest advertises two, and
redistributing it would mean sourcing and vendoring the MIT notice ourselves. Not disqualifying;
recorded because it is the kind of obligation that gets forgotten. Formualizer ships both texts
inside every published crate, byte-identical to the repo at the tag.

The chosen tree's full record — every crate, its declared expression, the branch relied on, and the
four features whose absence is what makes the count zero — is §The transitive crate tree below, and
the texts and the branch elected are §The pin.

## The pin

| | |
|---|---|
| Repository | `github.com/psu3d0/formualizer` |
| Tag | `v0.9.3` |
| Tag object | `72771cee2b2ed4751f593a8b090faa754511762e` |
| Crates, and the versions `cargo` resolves from that manifest | `formualizer-workbook` 0.9.3, `formualizer-eval` 0.9.3, `formualizer-macros` 0.9.3, `formualizer-parse` 3.1.2, `formualizer-common` 3.1.2 |
| Measured | 2026-11-28, `rust:1-bookworm` digest `sha256:9a73a5088750b4c95158ab26629c854c3d6fc4b173cb7bc8079ad252d8ed7bfa`, `rustc 1.98.1` |

`formualizer-parse` and `formualizer-common` are at 3.1.2 rather than 0.9.3 because they are
separately versioned members of the same workspace. That is not a mismatch, and a bump of one is not
a bump of the other.

Published `.crate` checksums, so a re-measurement can prove it read the same bytes:

```
formualizer          0.9.3  0200698699d0376ef3a7023b936d80f218c1204e782a662bc24dd572ae03cd43
formualizer-workbook 0.9.3  8628952700dab665d57c0fb102d6fb017aeb329a7d64d34f7e7bd790317a0a30
formualizer-eval     0.9.3  6fe4be1693b4fde2ee0f69890409fe7d8b5c6e605864c66dc9b2f6da565463b1
formualizer-parse    3.1.2  3c7cebdea0c3da7467fe6d75f1ffb5953da59a8c4a52b373e193e2bb253fa6e1
formualizer-common   3.1.2  dbadf259bc87f6052459556f625bf1a4c758714513019b198f3ffd7d11fc4fae
```

### The licence texts, read rather than looked up

| | Declared SPDX | `LICENSE-MIT` | `LICENSE-APACHE` |
|---|---|---|---|
| In every published `.crate` | `MIT OR Apache-2.0` | present, 1103 B, `a2d81ebc…` | present, 11358 B, `cfc7749b…` |
| In the repo at `v0.9.3` | — | present, **byte-identical** to the crate copy | present, **byte-identical** |

The manifest's expression was not taken on trust: both texts were fetched from the published
tarballs pulled from `static.crates.io` and from the repo at the matching tag, and compared byte for
byte. That matters because the comparison candidate failed it — IronCalc's published crates carry no
`LICENSE*` file at all and its `LICENSE-APACHE` is a 404 at `v0.8.3`, so its declared disjunction is
satisfiable on exactly one branch while the manifest advertises two.

### Which branch Rendlio takes, and why

**MIT**, for the five `formualizer-*` crates and therefore as the `licence` of the
`nativeComponents` entry. `MIT OR Apache-2.0` is a choice, and taking one branch discharges the
other: a redistributor owes the conditions of the licence it elects, not of both. Two reasons, and
the first is sufficient:

1. **It is the shorter obligation.** MIT's condition is notice retention. Apache-2.0 additionally
   requires a `NOTICE` file to be propagated when the upstream ships one, and a statement of changes
   on modified files — neither of which Rendlio needs, and each of which is a duty to get right in an
   artefact pipeline that already carries the notice obligations of FS-06 §2's twenty-six font
   faces.
2. **Both branches are on FS-00 §5's allow-list**, so this is a choice about what we owe, not about
   what we may take. Nothing here widens the allow-list, and electing the other branch would widen
   nothing either.

**The per-crate column below is not this election, and the difference is worth stating rather than
eliding.** The `relied on` value there is what the spike's classifier recorded: the first
allow-listed alternative **in declaration order**, preferring a plain identifier over one carrying
`WITH <exception>`. So `MIT OR Apache-2.0` reads as `MIT` and `Apache-2.0 OR MIT` reads as
`Apache-2.0`, and the distribution over the 103 rows is **78 `MIT`, 21 `Apache-2.0`, 2
`BSD-2-Clause`, 1 `Apache-2.0 AND MIT` (`arrow-array`) and 1 `MIT AND Unicode-3.0`
(`unicode-ident`, the case ADR-017 added `Unicode-3.0` for)**. Six of the 21 offer MIT as well and
are recorded `Apache-2.0` only because their manifest declares it first.

That is admissible and is left as it is, for two reasons. Every one of those five values is on the
allow-list, so the gate's question is answered identically either way; and recording the
declaration-order branch is the conservative direction — it can only over-state an obligation, never
under-state one. Re-electing MIT on those six would shorten the notice bill in §What ships where by
six entries and would mean hand-editing a measured artefact, which is the wrong trade for a bill
that is owed by nobody today.

## The transitive crate tree

**103 crates across the four RIDs, 0 outside FS-00 §5's allow-list.** Per RID: linux-x64 99,
win-x64 97, linux-arm64 99, osx-arm64 100 — the differences are the platform crates at the end of
the table, nothing else. The set is `cargo tree -e normal --target <triple>` (what actually links)
intersected with `cargo metadata` (each crate's own declared expression); the per-crate record the
table is generated from is committed at
`RE-1153-engine-spike-probes/licences/formualizer.tsv`.

**The tree, not the resolve graph.** `cargo metadata` alone over-reports, and the crate that makes
the distinction matter is `r-efi` (`MIT OR Apache-2.0 OR LGPL-2.1-or-later`): it is in the resolve
graph and in **none** of the four linked trees. An audit that read the resolve graph would have
reported an LGPL string that never ships. The committed `Cargo.lock` the gate reads is the resolve
graph, so the gate attests a **superset** of this table — deliberately, and recorded in
`tools/licence-gate/README.md` §11: a lock file cannot answer a per-target question, and attesting
more than links is the conservative direction.

### The four features disabled, and why the tree is clean only with them off

`formualizer-workbook`'s default feature set is `["json", "csv", "system-clock", "xlsx-recalc"]`,
and **every dependency is taken with `default-features = false`**. That is decision 2 above, and it
is normative rather than stylistic: with the defaults on, `zlib-rs` 0.6.7 — licence `Zlib`, **not**
on the allow-list — enters by two routes at once.

```
zlib-rs v0.6.7
└── flate2 v1.1.10
    ├── zip v7.2.0  ── formualizer-workbook   (its own `deflate` zip)
    └── zip v8.6.0  ── calamine v0.36.1 ── formualizer-workbook   (via xlsx-recalc)
```

| feature | what it is | why it is not needed |
|---|---|---|
| `xlsx-recalc` | pulls `calamine`, an `.xlsx` reader | Rendlio has its own OOXML reader (FS-01) and the shim receives a values snapshot over the ABI. An xlsx reader inside the engine is the one thing this architecture guarantees is dead weight. |
| `json` | a workbook serialisation backend | unreachable for the same reason |
| `csv` | a workbook serialisation backend | unreachable for the same reason |
| `system-clock` | gives `NOW()`/`TODAY()` ambient time | turned off deliberately and separately, so `DeterministicMode` is the only clock — §Isolation |

With those four off, `zlib-rs`, `zip`, `quick-xml`, `calamine`, `memmap2` and 43 further crates
leave the tree, and the answer is 0 blockers on every RID. **Re-enabling any of the four is a
licence-policy change and needs its own ADR under FS-00 §5** — and it is not a change a reviewer has
to notice, because the crate would arrive in the `Cargo.lock` and fail DEP004 by name.

### Every crate, its declared expression and the branch relied on

No `GPL`, `AGPL`, `LGPL`, `CC-BY-SA`, `BUSL` or `SSPL` string appears anywhere in this table.

<!-- generated from RE-1153-engine-spike-probes/licences/formualizer.tsv -->

| crate | version | declared SPDX | relied on | RIDs it links on |
|---|---|---|---|---|
| `ahash` | 0.8.12 | `MIT OR Apache-2.0` | `MIT` | all four |
| `aho-corasick` | 1.1.5 | `Unlicense OR MIT` | `MIT` | all four |
| `arrow` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-arith` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-array` | 59.3.0 | `Apache-2.0 AND MIT` | `Apache-2.0 AND MIT` | all four |
| `arrow-buffer` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-cast` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-csv` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-data` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-ipc` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-json` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-ord` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-row` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-schema` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-select` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `arrow-string` | 59.3.0 | `Apache-2.0` | `Apache-2.0` | all four |
| `atoi` | 2.0.0 | `MIT` | `MIT` | all four |
| `base64` | 0.23.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `bitflags` | 2.13.2 | `MIT OR Apache-2.0` | `MIT` | all four |
| `block-buffer` | 0.10.4 | `MIT OR Apache-2.0` | `MIT` | all four |
| `bumpalo` | 3.20.3 | `MIT OR Apache-2.0` | `MIT` | all four |
| `bytes` | 1.12.1 | `MIT` | `MIT` | all four |
| `cfg-if` | 1.0.4 | `MIT OR Apache-2.0` | `MIT` | all four |
| `chrono` | 0.4.45 | `MIT OR Apache-2.0` | `MIT` | all four |
| `core-foundation-sys` | 0.8.7 | `MIT OR Apache-2.0` | `MIT` | osx-arm64 |
| `cpufeatures` | 0.2.17 | `MIT OR Apache-2.0` | `MIT` | all four |
| `crossbeam-deque` | 0.8.8 | `MIT OR Apache-2.0` | `MIT` | all four |
| `crossbeam-epoch` | 0.9.21 | `MIT OR Apache-2.0` | `MIT` | all four |
| `crossbeam-utils` | 0.8.23 | `MIT OR Apache-2.0` | `MIT` | all four |
| `crypto-common` | 0.1.7 | `MIT OR Apache-2.0` | `MIT` | all four |
| `csv` | 1.4.0 | `Unlicense/MIT` | `MIT` | all four |
| `csv-core` | 0.1.13 | `Unlicense/MIT` | `MIT` | all four |
| `dashmap` | 6.2.1 | `MIT` | `MIT` | all four |
| `digest` | 0.10.7 | `MIT OR Apache-2.0` | `MIT` | all four |
| `either` | 1.18.0 | `MIT OR Apache-2.0` | `MIT` | all four |
| `equivalent` | 1.0.2 | `Apache-2.0 OR MIT` | `Apache-2.0` | all four |
| `errno` | 0.3.14 | `MIT OR Apache-2.0` | `MIT` | osx-arm64 |
| `fastrand` | 2.5.0 | `Apache-2.0 OR MIT` | `Apache-2.0` | all four |
| `flatbuffers` | 25.12.19 | `Apache-2.0` | `Apache-2.0` | all four |
| `formualizer-common` | 3.1.2 | `MIT OR Apache-2.0` | `MIT` | all four |
| `formualizer-eval` | 0.9.3 | `MIT OR Apache-2.0` | `MIT` | all four |
| `formualizer-macros` | 0.9.3 | `MIT OR Apache-2.0` | `MIT` | all four |
| `formualizer-parse` | 3.1.2 | `MIT OR Apache-2.0` | `MIT` | all four |
| `formualizer-workbook` | 0.9.3 | `MIT OR Apache-2.0` | `MIT` | all four |
| `generic-array` | 0.14.7 | `MIT` | `MIT` | all four |
| `getrandom` | 0.3.4 | `MIT OR Apache-2.0` | `MIT` | all four |
| `getrandom` | 0.4.3 | `MIT OR Apache-2.0` | `MIT` | all four |
| `half` | 2.7.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `hashbrown` | 0.14.5 | `MIT OR Apache-2.0` | `MIT` | all four |
| `hashbrown` | 0.17.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `iana-time-zone` | 0.1.65 | `MIT OR Apache-2.0` | `MIT` | linux-x64, linux-arm64, osx-arm64 |
| `indexmap` | 2.14.2 | `Apache-2.0 OR MIT` | `Apache-2.0` | all four |
| `itoa` | 1.0.18 | `MIT OR Apache-2.0` | `MIT` | all four |
| `lexical-core` | 1.0.6 | `MIT/Apache-2.0` | `MIT` | all four |
| `lexical-parse-float` | 1.0.6 | `MIT/Apache-2.0` | `MIT` | all four |
| `lexical-parse-integer` | 1.0.6 | `MIT/Apache-2.0` | `MIT` | all four |
| `lexical-util` | 1.0.7 | `MIT/Apache-2.0` | `MIT` | all four |
| `lexical-write-float` | 1.0.6 | `MIT/Apache-2.0` | `MIT` | all four |
| `lexical-write-integer` | 1.0.6 | `MIT/Apache-2.0` | `MIT` | all four |
| `libc` | 0.2.189 | `MIT OR Apache-2.0` | `MIT` | linux-x64, linux-arm64, osx-arm64 |
| `libm` | 0.2.16 | `MIT` | `MIT` | all four |
| `linux-raw-sys` | 0.12.1 | `Apache-2.0 WITH LLVM-exception OR Apache-2.0 OR MIT` | `Apache-2.0` | linux-x64, linux-arm64 |
| `lock_api` | 0.4.14 | `MIT OR Apache-2.0` | `MIT` | all four |
| `memchr` | 2.8.3 | `Unlicense OR MIT` | `MIT` | all four |
| `num-bigint` | 0.5.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `num-complex` | 0.4.6 | `MIT OR Apache-2.0` | `MIT` | all four |
| `num-integer` | 0.1.47 | `MIT OR Apache-2.0` | `MIT` | all four |
| `num-traits` | 0.2.19 | `MIT OR Apache-2.0` | `MIT` | all four |
| `once_cell` | 1.21.4 | `MIT OR Apache-2.0` | `MIT` | all four |
| `parking_lot` | 0.12.5 | `MIT OR Apache-2.0` | `MIT` | all four |
| `parking_lot_core` | 0.9.12 | `MIT OR Apache-2.0` | `MIT` | all four |
| `proc-macro2` | 1.0.107 | `MIT OR Apache-2.0` | `MIT` | all four |
| `quote` | 1.0.47 | `MIT OR Apache-2.0` | `MIT` | all four |
| `rand` | 0.8.8 | `MIT OR Apache-2.0` | `MIT` | all four |
| `rand_core` | 0.6.4 | `MIT OR Apache-2.0` | `MIT` | all four |
| `rayon` | 1.12.0 | `MIT OR Apache-2.0` | `MIT` | all four |
| `rayon-core` | 1.13.0 | `MIT OR Apache-2.0` | `MIT` | all four |
| `regex` | 1.13.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `regex-automata` | 0.4.18 | `MIT OR Apache-2.0` | `MIT` | all four |
| `regex-syntax` | 0.8.11 | `MIT OR Apache-2.0` | `MIT` | all four |
| `rustc-hash` | 1.1.0 | `Apache-2.0/MIT` | `Apache-2.0` | all four |
| `rustix` | 1.1.4 | `Apache-2.0 WITH LLVM-exception OR Apache-2.0 OR MIT` | `Apache-2.0` | linux-x64, linux-arm64, osx-arm64 |
| `ryu` | 1.0.23 | `Apache-2.0 OR BSL-1.0` | `Apache-2.0` | all four |
| `scopeguard` | 1.2.0 | `MIT OR Apache-2.0` | `MIT` | all four |
| `serde` | 1.0.229 | `MIT OR Apache-2.0` | `MIT` | all four |
| `serde_core` | 1.0.229 | `MIT OR Apache-2.0` | `MIT` | all four |
| `serde_derive` | 1.0.229 | `MIT OR Apache-2.0` | `MIT` | all four |
| `serde_json` | 1.0.151 | `MIT OR Apache-2.0` | `MIT` | all four |
| `sha2` | 0.10.9 | `MIT OR Apache-2.0` | `MIT` | all four |
| `simdutf8` | 0.1.5 | `MIT OR Apache-2.0` | `MIT` | all four |
| `smallvec` | 1.16.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `syn` | 2.0.119 | `MIT OR Apache-2.0` | `MIT` | all four |
| `syn` | 3.0.5 | `MIT OR Apache-2.0` | `MIT` | all four |
| `tempfile` | 3.27.0 | `MIT OR Apache-2.0` | `MIT` | all four |
| `thiserror` | 2.0.20 | `MIT OR Apache-2.0` | `MIT` | all four |
| `thiserror-impl` | 2.0.20 | `MIT OR Apache-2.0` | `MIT` | all four |
| `typenum` | 1.20.1 | `MIT OR Apache-2.0` | `MIT` | all four |
| `unicode-ident` | 1.0.24 | `(MIT OR Apache-2.0) AND Unicode-3.0` | `MIT AND Unicode-3.0` | all four |
| `windows-link` | 0.2.1 | `MIT OR Apache-2.0` | `MIT` | win-x64 |
| `windows-sys` | 0.61.2 | `MIT OR Apache-2.0` | `MIT` | win-x64 |
| `zerocopy` | 0.8.57 | `BSD-2-Clause OR Apache-2.0 OR MIT` | `BSD-2-Clause` | all four |
| `zerocopy-derive` | 0.8.57 | `BSD-2-Clause OR Apache-2.0 OR MIT` | `BSD-2-Clause` | all four |
| `zmij` | 1.0.23 | `MIT` | `MIT` | all four |

## Isolation — FS-11 §5.4

FS-11 §5.4 requires that "the engine receives only the workbook model data … it has no file-system,
clock, RNG, or network access paths — the shim compiles the engines with any such features
disabled." Each of the four, measured rather than argued:

| | How it is closed | Evidence |
|---|---|---|
| **Clock** | `DeterministicMode::Enabled { timestamp_utc, timezone }` on `EvalConfig`, with the `system-clock` feature **off**. With it off there is no ambient time to fall back to, so FS-11 §3.5's frozen parameters stop being defence-in-depth and become the only clock. | `TODAY()` and `NOW()` both `num:36526` under a 2000-01-01 injection, stable across two calls |
| **RNG** | `rand 0.8.8` with `small_rng` only. **`getrandom` is not reachable from `rand`** in the linked tree, and `EvalConfig::workbook_seed` defaults to a fixed constant (`17361606158148326741`) rather than to entropy. The upstream's own manifest states the intent — *"SmallRng + seeded PRNG only; no OsRng / getrandom at runtime"* — and the measurement agrees with it. | `RAND()` returns `0.8262535308531909` on both calls; `RANDBETWEEN(1,10)` returns `5` both times; `RANDARRAY(1,1)` stable. The whole 66-expression inventory hashes to one SHA-256 across two fresh processes **and across linux-x64 and win-x64** — 202 comparable lines, 0 differ. |
| **Network** | No network crate is in the linked tree: `reqwest` sits behind the non-default `webservice` feature. `WEBSERVICE` and `RTD` are not registered, so they answer `#NAME?` before any refusal is needed — and the shim refuses them by name at preflight anyway (FS-11 §3.4). | 0 network crates over the four RIDs |
| **Filesystem** | File I/O in the crate that is linked is `NativeTopologyScratch` in `formualizer-eval`, reachable only from the FormulaPlane `ExactNativeScratch` topology strategy. `FormulaPlaneMode::Off` is `#[default]` and span evaluation is documented as opt-in through configuration; the probe read the live value back. | `item5.formula_plane_mode Off`; files created in `TEMP` over a whole probe run: **0** at start and **0** at end |

**One residual, and it is named rather than waved at.** `formualizer-workbook` declares `tempfile`
outside any feature gate, so it *links* even with every file backend compiled out. Its only call
sites are in `cache_recalculate.rs` and the `calamine` backend, both of which
`default-features = false` compiles away; it is licence-clean (`MIT OR Apache-2.0`) and unreachable
from any path the shim calls. Linked-and-unreachable is not the same as absent, so it is carried as
`OPEN-B` with a concrete remedy: implement `formualizer-eval`'s resolver traits over the shim's own
values snapshot and drop `formualizer-workbook` entirely, which also drops `rustix`, `fastrand` and
one `getrandom`. That is a tightening of a tree that already passes, not a condition of this
decision.

**`INFO` is not registered at all**, which is worth stating because the alternative registers it and
`INFO("system")` returns `linux` on linux-x64 and `windows` on win-x64 — a cell value that changes
with the host, inside the isolation boundary this section is about.

## Cross-RID build

`release.yml` publishes `win-x64 linux-x64 linux-arm64 osx-arm64` from one `ubuntu-latest` runner
today, because `dotnet publish -r <rid>` cross-publishes without a native toolchain. **A Rust
`cdylib` does not**, and that is the largest single consequence of this decision. Measured by
building each probe for each target inside the container with only `gcc-aarch64-linux-gnu` and
`g++-mingw-w64-x86-64` installed:

| Target | RID | Result |
|---|---|---|
| `x86_64-unknown-linux-gnu` | linux-x64 | **OK**, 235 s |
| `aarch64-unknown-linux-gnu` | linux-arm64 | **OK**, 260 s |
| `x86_64-pc-windows-gnu` | win-x64 (GNU ABI) | **OK**, 285 s |
| `x86_64-pc-windows-msvc` | win-x64 (MSVC ABI) | **FAILED** — ``linker `link.exe` not found`` |
| `aarch64-apple-darwin` | osx-arm64 | **FAILED** — ``linking with `cc` failed`` |

Both failures are linker availability, not compilation: `rustup target add` succeeded for all five
and every crate compiled. This is a property of building Rust on Ubuntu, not of the engine — the
comparison candidate fails the same two targets identically — so it does not bear on the choice, only
on the pipeline.

**Decision: per-OS runner jobs.** The native step becomes a matrix over `ubuntu-latest`,
`windows-latest` and `macos-latest`, each building its own targets with its platform's own linker,
and the resulting `runtimes/<rid>/native/` payloads are collected by the existing Ubuntu job that
does the `dotnet publish`. The two alternatives and what each costs:

| Option | Cost |
|---|---|
| **Per-OS runner jobs** (taken) | Three runners instead of one, and an artefact hand-off between jobs. No new tool, no new licence question, and each target is built by the toolchain its platform ships. |
| `cargo-xwin` + `cargo-zigbuild`/`osxcross` | Stays on one runner, and adds two build tools to the supply chain — plus, for the Apple target, **redistribution of the Apple SDK, which is its own licence question** and not one FS-00 §5's allow-list can answer. Refused for that reason rather than on convenience. |
| Accept a GNU-ABI `.dll` on win-x64 | Free today, and it is a mixed-CRT decision on the platform most Rendlio Sheets users run: a `-gnu` `cdylib` beside an MSVC-built .NET host. Refused — a licence ADR is the wrong place to take a runtime-ABI risk, and win-x64 is the wrong RID to take it on. |

**Scope note.** This ADR scopes the shim to `release.yml`'s four RIDs. FS-11 §5.3 additionally names
`osx-x64`, which `release.yml` does not publish and which the spike therefore did not measure; the
`nativeComponents` entry's `rids` list is the four, and adding a fifth is a measurement, not an edit.

Build cost is real and measured: a cold `cargo build --release` took 235 s, 260 s and 285 s for the
three targets that work, on a container with a warm registry cache, and the prototype's `cdylib` is
13,538,584 bytes on linux-x64.

## What ships where — and what we owe today

The containment question ADR-012 models, per artefact. **Today the answer is nothing, and the reason
is that nothing is built yet** — but the table is written now because the duties attach on the first
release that carries the binary, and the point of recording them before the code is that the
obligation arrives with a checklist rather than as a discovery.

| Artefact | Does the shim ship in it? | What is owed when it does |
|---|---|---|
| CLI archives (`rendlio-<ver>-<rid>.zip`/`.tar.gz`) | **Yes**, as `runtimes/<rid>/native/` inside the self-contained publish | Notice retention for each crate's recorded branch: MIT for 78, Apache-2.0 for 21, BSD-2-Clause for 2, and both halves of the two conjunctions (`arrow-array`, `unicode-ident`). **Four distinct texts across 103 crates**, not one per crate — MIT, Apache-2.0, BSD-2-Clause and the Unicode licence — plus each crate's own copyright line. The archives already carry `LICENSE.txt` and `NOTICE`, which is where they go. |
| `Rendlio.Sheets.Tool` (the dotnet tool) | **Yes**, same payload | Same bill, in the package's own licence/notice files |
| `Rendlio.Sheets` (the library package) | **Yes**, once `Rendlio.Recalc` ships — FS-11 §5.3 puts the natives "inside the `Rendlio` package family" and makes `Rendlio.Recalc` the only project permitted to P/Invoke the shim | Same bill. This is the artefact where the duty is most easily missed, because a consumer's own build pulls the natives transitively. |
| `ghcr.io/rendlio/sheets` container image | **Yes**, in the `/opt/rendlio` layer | Same bill, plus the image's own licence metadata |
| The CycloneDX SBOM (both workflows) | **The components do**, not the binary | Nothing — but the SBOM is how the bill above is *derivable* rather than remembered: `licence-gate sbom-merge` writes one `type: library` component per crate with `purl: pkg:cargo/<name>@<version>` and its SPDX id, so a consumer's scanner and a notice generator read the same list the gate checked. |

Two things are **not** owed, and saying so is the point of the table:

- **No source disclosure, no reciprocal obligation, no attribution beyond notice retention.** Every
  licence in the tree is MIT, Apache-2.0, BSD-2-Clause or Unicode-3.0. FS-00 §5's banned families
  appear nowhere in it.
- **Nothing today.** No artefact currently contains the shim, because the shim does not exist. That
  is the same shape as ADR-012's answer and it rests on the same fact rather than on a licence: a
  duty of redistribution is owed by whoever redistributes, and this repo redistributes nothing that
  contains these crates.

## What holds this to the tree

An ADR is prose, and prose stops describing the tree in one commit. The half that does not:

- **`spec/dependency-policy.json`'s `nativeComponents` register** carries one entry per shipped
  native library: the pin above, the RIDs, the two committed files the gate reads, and one row per
  crate with its name, its exact version and the branch relied on. `evidence` on that entry is a
  pointer at this document.
- **`tools/licence-gate`** (README §11) reads the committed `Cargo.lock` and the committed crate-
  licence snapshot and fails the build on: a crate the lock resolves and the register does not
  attest (DEP003); an attested licence off the allow-list or in a banned family (DEP004/DEP005),
  which is exactly how a re-enabled `xlsx-recalc` would announce itself; an attestation the lock no
  longer resolves (DEP010); a crate whose own declared expression does not permit the branch
  attested (DEP011) — the relicensing check; a crate declaring no licence at all (DEP012); a lock and
  a snapshot describing different crate sets (DEP018); and **a `Cargo.lock` anywhere in the working
  tree that no entry names (DEP017)**, which is the rule that made the empty register load-bearing:
  the shim's first commit brought a lock file, and it could not land without bringing its
  attestation too — `d9d93c1ad` brought both. The sweep reads the filesystem rather than the index,
  which is the direction that makes it useful — the developer it is for has not committed yet —
  with one carve-out:
  the unpublished discovery notes, where re-running a spike probe under decision 7 writes a lock that
  measures an upstream and ships nothing (README §11, and `.gitignore` covers the same paths).
- **`licence-gate sbom-merge`** puts the crates into both CycloneDX BOMs, which FS-12 §15.3's
  generator cannot do — it enumerates the NuGet graph, and a crate compiled into a `cdylib` is in no
  part of it.
- **`.github/dependabot.yml`** runs the `cargo` ecosystem weekly (FS-12 §15.2) over
  `/native/rendlio-recalc-shim` — decision 10's path — so a bump arrives as a PR that reddens the
  gate until the attestation moves with it. That the two agree is itself asserted:
  `licence-gate.Tests` reads the committed `.github/dependabot.yml` and requires every
  `nativeComponents` entry's `cargoLock` directory to appear as a `cargo` `directory:`. It was
  vacuous while the register was `[]` and turned on with the same commit DEP017 did, `d9d93c1ad`.
  What it catches is a crate tree nothing watches, and the updater's own weekly red is not a
  substitute for it: a bump-watcher pointed at a directory nothing creates fails that job every
  week (see the 2026-12-03 amendment note at the head of this document), but no gate and no test in
  this repository reads its conclusion — so from inside the tree the watched crate tree and the
  unwatched one still look identical.

## Consequences

**Accepted.**

- **`release.yml` stops being a single Ubuntu job**, by decision 8. The measurement, the two refused
  alternatives and what each costs are §Cross-RID build; the short form is that a Rust `cdylib` does
  not cross-link from Ubuntu to win-x64 MSVC or to osx-arm64, both for want of a linker rather than
  a compiler. This is the largest single consequence of the decision and it is a pipeline cost, not
  an engine one: IronCalc fails the same two targets identically. The workflow edit belongs to the
  child that lands the shim; nothing in `release.yml` changes until there is a `cdylib` to build.
- A Rust build enters CI at all. ADR-003 already permits this shape — Rust as a pre-built native
  library behind FFI — but CI has never built one, and `runtimes/<rid>/native/` grows a payload:
  the prototype's `cdylib` is 13.5 MB on linux-x64. Build cost is real and measured: a cold
  `cargo build --release` took 235 s, 260 s and 285 s for the three targets that work, on a
  container with a warm registry cache.
- A pinned upstream that moves fast. Formualizer published 31 versions between 2026-01-30 and
  2026-09-11; 0.9.3 is the newest of them. Pinning is exact, `Cargo.lock` is
  checked in (FS-11 §5.3), and a bump is a re-run of this spike's probes, not a version edit.
- Arrow. `formualizer-eval` is Arrow-backed, and 14 of the tree's 99 crates are `arrow-*` — before
  counting what they pull in turn (`flatbuffers`, the six `lexical-*` crates, `half`, `ahash`,
  `bytes`, `base64`, `num-bigint`). IronCalc's tree is 45. That is the price of the engine, it is
  licence-clean, and it is not an argument the other way: the smaller tree failed on capability.
- The shim carries four correctness obligations (decision 4). Each is a place where "the engine
  does it" would be wrong, so each needs a test that fails if the shim stops doing it.

**Rejected, and what that costs.**

- IronCalc is out for this scope. If Formualizer becomes unavailable, the fallback is **not**
  IronCalc-with-workarounds: items 3 and 10 are not workaround-shaped. It is a fresh spike, and the
  URS NEVER list still forbids an in-house engine.

## OPEN-E, closed: FS-11 §5.2's C ABI grows `evaluate_formatting`

The one residual this ADR had to answer before it could be accepted. FS-11 §5.2's sketch has
`rendlio_recalc_v1_evaluate(wb, closure, len, out)`, whose unit is a **print closure** — a set of
cells to evaluate and substitute. A conditional-formatting rule is not that shape: its unit is one
*expression*, one *anchor*, and the *set of cells the rule covers*, and the same expression is
evaluated once per covered cell against a different origin.

**Decision: §5.2 grows an eighth entry point,**
`rendlio_recalc_v1_evaluate_formatting(wb, req, len, out)`, rather than this scope bending
`evaluate` around a unit it does not have. Three reasons, in order:

1. **Reusing `evaluate` would require inventing a closure that does not exist.** There is no set of
   *cells to substitute* here — nothing is written back to any cell, and FS-11 §3.1 step 5's
   substitution rule must not reach this path at all. Passing a synthetic closure whose results are
   discarded would put the fresh/stale machinery one call away from a path that has no business
   touching it, which is the constraint (§1 constraint 2) the whole engine choice turned on.
2. **The re-anchoring belongs to the request, not to the caller.** FS-04 §5.1's Δ is a function of
   (anchor, covered cell), and decision 4 makes the AST walk the shim's own work. An entry point
   whose request is (expression, anchor, cells[]) lets the shim parse once and walk per cell; over
   `evaluate` the caller would have to pre-expand the rule into one request per cell and marshal the
   expression text N times, which is the cost the columnar wire format (decision 5) exists to avoid.
3. **It is additive.** The existing eight signatures do not change, `evaluate` keeps its closure
   unit for the M4 `strict-v1` programme, and a shim that exports both serves both scopes. The
   prototype exports all eight `rendlio_recalc_v1_*` symbols today and its tests drive the Gantt
   rule through this one (`the_gantt_rule_evaluates_through_the_c_abi`), so the shape is measured
   rather than proposed.

The refusal statuses ride on the same entry point and are part of what makes it the right unit: a
rule refused under FS-11 §3.4 or §3.2 comes back as a **nonzero status with no values written**
(`ERR_REFUSED` for the excluded list and for an unparseable formula, `ERR_LIMIT` for the structural
maxima). A refusal spelled as a `#NAME?` in each covered cell would read, under FS-04 §5.1, as a
rule that silently matches nothing — the opposite of §3.3's refuse-the-conversion-entirely.

FS-11 §5.2's sketch is normative and this ADR does not edit it; adding the signature there was to be
the shim child's first FS edit, and this section is the decision it carries out.

**Carried out earlier than that — RE-1173, 2026-11-28.** That change extended FS-11 §5 to serve the
formatting scope (§2.7) and could not leave the sketch naming a different entry point for it, so
§5.2 carries `evaluate_formatting` today and the `*_expression(s)` pair it had grown in the interim
is gone: the prepare/evaluate split is now the *interior* of this one call, selected by whether the
request's cell list is empty, and lives in FS-11 §4's managed contract rather than in the ABI.
FS-11's `OPEN-15` row records the reconciliation and what it had to add — this section spells a per-rule
refusal as a nonzero status, FS-11 §5 had spelled it as a successful call carrying the payload, and
FS-11 now states this one. Nothing in the decision above moved.

**Not decided here.** Five residuals remain in the memo's table: `OPEN-A` (extract the four staged
templates' real CF formula texts and re-run the coverage item against them), `OPEN-B` (whether the
shim drops `formualizer-workbook` to shed the linked-but-unreachable `tempfile` — §Isolation),
`OPEN-C` (re-measure `ahash`'s hash-seed randomness at the M4 sub-gate's 100k-cell scale),
`OPEN-D` (whether the function registry is snapshotted once at `create` or per call) and `OPEN-F`
(pin policy for a fast-moving upstream), which decision 7 answers for this scope — exact pin, and a
bump is a re-run of the probes — and which stays open as a *programme* question about cadence.
