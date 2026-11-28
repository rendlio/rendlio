# ADR-018 — Formualizer is the external formula engine for conditional-formatting evaluation

**Status:** proposed
**Context:** FS-11 §1 (design constraints — no own engine; tokenise for detection only; never mix
fresh and stale), FS-11 §3.2 (print closure, defined names, structural limits), FS-11 §3.4
(excluded-by-design functions), FS-11 §3.5 (frozen clock, timezone and seed), FS-11 §4
(`IRecalcEngine` and `EngineValue`), FS-11 §5 (native integration, the `rendlio-recalc-shim` C ABI
sketch, isolation), FS-11 OPEN-1 (wire format), FS-04 §5.1 (`cellIs` operand re-anchoring),
FS-00 §5 (licence policy; widening the allow-list needs its own ADR), FS-12 §15 (supply chain),
ADR-002 (cached values first; recalculation only via external permissive engines; Formualizer
primary, IronCalc fallback), ADR-003 (.NET core; Rust consumed as pre-built native libraries).
Evidence: `docs/internal/discovery/RE-1153-engine-spike.md` and the prototype beside it.
Tracker: RE-1172, under the RE-1153 programme.

**This ADR is a draft.** RE-1172 produced its evidence and deliberately does not accept it;
RE-1153's phase-1b step does, or amends it. Nothing has been acted on: no package reference
exists, no entry has been added to `spec/dependency-policy.json`, and no engine code has been
written.

## Decision

1. **Formualizer** — the crates `formualizer-eval` 0.9.3, `formualizer-parse` 3.1.2 and
   `formualizer-common` 3.1.2, reached through `formualizer-workbook` 0.9.3 — is the external
   formula engine for RE-1153's conditional-formatting evaluation. **IronCalc is not the fallback
   for this scope**; it is disqualified on evidence, not deferred. ADR-002's naming of it as the
   fallback stands for the M4 `--recalculate=strict-v1` programme, which this ADR does not touch.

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

4. **The shim owns four things the engine does not do, or does differently from the FS.**
   - FS-04 §5.1 re-anchoring, as an AST walk over `formualizer-parse`'s public `ReferenceType`
     nodes — never a text rewrite (FS-11 §1 constraint 1). The engine's own offset path is
     `pub(crate)` **and** returns `#REF!` where FS-04 §5.1 wraps modulo 1,048,576 / 16,384.
   - All three of FS-11 §3.2's structural limits. The parser enforces only nesting, and at 72
     rather than 64.
   - Normalising `LiteralValue::Int` to `f64` at the ABI boundary: FS-11 §4's `EngineValue` has one
     numeric kind and the engine returns two.
   - Pre-evaluating a defined name whose text is a formula (`today = TODAY()`) once against the
     frozen clock and registering the result as `NamedDefinition::Literal`. The engine accepts such
     a definition and does not resolve it on the ad-hoc evaluation path.

5. **The C ABI wire format is a columnar buffer, not UTF-8 JSON** — FS-11 OPEN-1 answered. Three
   planes (a kind byte, an `f64` little-endian word, a pooled UTF-8 string plane with `u32`
   offsets) plus a sparse address plane. On a 200,000-cell values snapshot: 2,755,507 bytes against
   JSON's 3,893,657 (**1.41× smaller**) and a 9–17 ms round trip against JSON's 623–742 ms
   (**36–82× faster**, and ~2,100× on the read alone). FlatBuffers was not measured and is not
   proposed: it would add a dependency and a schema compiler to answer a question a 200-line
   hand-rolled codec already answers.

6. **`spec/recalc-profile-v1.yaml`'s `engine:` field reads `formualizer`** when this scope
   publishes a profile, and `engineVersion` pins an exact version rather than a range.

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
| RNG | `rand` with `small_rng` only, no `getrandom` in the tree; `RAND()` returns the same double on every call | `rand` with `default, getrandom, std_rng`; `RAND()`, `RANDBETWEEN()` and `RANDARRAY()` all differ call to call, with no seam to seed them |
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

No GPL-family, CC-BY-SA, BUSL or SSPL string appears anywhere in either shipping tree. The only
non-MIT/Apache reliances are `BSD-2-Clause` (`zerocopy`, `zerocopy-derive` — `MIT` equally
available), `Unicode-3.0` (`unicode-ident`, the case ADR-017 added it for) and `Apache-2.0 AND MIT`
(Arrow).

Formualizer additionally ships `LICENSE-MIT` and `LICENSE-APACHE` inside every published crate,
byte-identical to the repo at `v0.9.3`. **IronCalc ships neither**, and `LICENSE-APACHE` is a 404
in the repo at `v0.8.3` — so its declared `MIT OR Apache-2.0` is satisfiable on one branch, and
redistributing it would mean sourcing and vendoring the MIT notice ourselves. Not disqualifying;
recorded because it is the kind of obligation that gets forgotten.

## Consequences

**Accepted.**

- **`release.yml` cannot stay a single Ubuntu job.** It publishes all four RIDs from one
  `ubuntu-latest` runner today, because `dotnet publish -r <rid>` cross-publishes without a native
  toolchain. A Rust `cdylib` does not: measured, `linux-x64`, `linux-arm64` and `x86_64-pc-windows-gnu`
  build there with two apt packages, while `x86_64-pc-windows-msvc` (``linker `link.exe` not
  found``) and `aarch64-apple-darwin` (``linking with `cc` failed``) do not. Both failures are
  linker availability — every crate compiled. Closing them means `cargo-xwin` and
  `cargo-zigbuild`/`osxcross`, or per-OS runner jobs, or accepting a GNU-ABI `.dll` next to an
  MSVC-built .NET host. This is the largest single consequence of the decision and it is a
  pipeline cost, not an engine one: IronCalc fails the same two targets identically.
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

**Not decided here.** The six residuals are in the memo's table (`OPEN-A`…`OPEN-F`). One of them
is ADR-018's own to close before it is accepted: **OPEN-E**, whether FS-11 §5.2's C ABI grows an
`evaluate_formatting` entry point whose unit is (expression, anchor, cells[]) or this scope reuses
`evaluate` over a closure of cells.
