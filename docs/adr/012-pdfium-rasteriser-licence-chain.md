# ADR-012 — pdfium rasterisation for the FS-13 harness: `PDFtoImage` 5.1.1, and the licence chain of the natives it pins

**Status:** accepted (`Directory.Packages.props`, `spec/dependency-policy.json`; resolves FS-13 OPEN-1)
**Context:** FS-13 §3 step 2 ("Renderer: pdfium via the PDFtoImage NuGet package … licence chain
audit is OPEN-1"), FS-13 Open-decisions OPEN-1, FS-00 §5 (every new package, including test-only,
needs an ADR + a `spec/dependency-policy.json` row), `docs/DEVELOPMENT.md` §5 ("Permissively-licensed
OSS … may be used *as dependencies* … — record it in an ADR + SBOM"), CONTRIBUTING.md ("Dependency
licences: MIT/Apache-2.0/BSD/OFL only"). Tracker: RE-606.

## Decision

**Outcome A — usable.** The FS-13 §3 step 2 rasteriser is `PDFtoImage`, pinned at **5.1.1**, scoped
`projects-only` to `tests/Rendlio.Harness.Pipeline`, which holds the reference, and the six
projects that reach it transitively (amended 2026-11-19, RE-1047 and 2026-11-23, RE-1099; see
"Do we owe anything today", which is where the scope does its work). Nothing in the chain carries a copyleft or commercial
licence; every component resolves to a licence already on the FS-00 §5 allow-list. The fallback in
OPEN-1 (a pdfium build we compile ourselves, invoked as an external process) is **not** taken.

**Amended 2026-11-21 (RE-624) — `PdfPig` joins this scope, and nothing else about the decision
moves.** ADR-007's `PdfPig` was `projects-only` to `tests/Rendlio.Harness` alone. FS-13 §3 step 4
builds its text-region masks from "oracle word bounding boxes" and its table masks "via PdfPig path
enumeration", §3 step 5 extracts both text layers "with PdfPig (harness-only dependency,
approved)", and §7 says the `score` verb runs "Steps 1–6" — so since the RE-1047 lift, when
`harness` began reaching step code only through `tests/Rendlio.Harness.Pipeline`, the reader has to
resolve in that library or steps 4–5 are inert in every run the FS specifies. It does, and its
`projects` row was therefore **exactly the same six directories** as the six ids above.
`tests/Rendlio.Harness` keeps its own `PackageReference` as well, because three of its rows bind the
reader directly to prove the §Fixtures pairs extractable; that is a second name on the list, not a
seventh directory. This is a **scope** amendment to an already-approved row, not an allow-list
change: `PdfPig` 0.1.15 is Apache-2.0, which FS-00 §5 admits and ADR-007 attested, and it is pure
managed with no native assets, so it adds no component to the per-component table below and no
platform to reason about. What it does inherit is the containment argument, verbatim — see "Do we
owe anything today".

**Amended 2026-12-29 (RE-1905): one more member of the harness family.**
`tests/Rendlio.Harness.RealWorkbooks` holds every page of a real workbook beside Excel's page, so it
rasterises both PDFs and reads the words of both in its own process. It references the pipeline and names
`PdfPig` itself, as `tests/Rendlio.Harness.Cli` does. The six pdfium rows are **eight** directories with it
and the reader's row is **seven**. It is `IsPackable=false`, lies outside `src/**` and references no engine
project: it starts the built program. No package, version or licence moves.

**Amended 2026-11-23 (RE-1099) — the rasteriser's scope grows by one ENGINE test project, and
`PdfPig`'s does not follow it. The two rows are no longer the same list.** FS-07's Fixtures row
`PNG/pdf-raster-agreement` compares a PNG against a rasterised PDF page, so one process has to hold
both back-ends *and* step 2's renderer. Both emitters are under `src/**`, and the rule stated in
`tests/Rendlio.Harness.Pipeline`'s csproj is that no project in this closure references an engine
project — a byte factory that followed the code under test could not falsify it — so the edge points
inward: `tests/Rendlio.Render.Png.Tests` references the pipeline, and the pdfium chain's `projects`
row becomes **seven** directories. Nothing in the argument below moves for it, and that is checked
rather than assumed: the new referrer is `IsPackable=false`, is not under `src/**`, and its own
engine references point *out* of it exactly as `tests/Rendlio.Harness.Cli`'s do, so pdfium still
cannot travel an edge into a shipped artefact.

`PdfPig` stays at six. FS-12 §15.6 says normatively that the reader "appears only inside the
`tests/Rendlio.Harness*` family's dependency graph", and the engine reads no PDF — so letting the
reader ride the new edge would either falsify that clause or, reworded to `tests/Rendlio.*`, leave
it asserting nothing. The pipeline therefore marks its `PdfPig` reference `PrivateAssets="all"`,
which stops the package at the projects that name it. Two consequences worth stating plainly,
because both were measured rather than assumed:

- `PrivateAssets="all"` withholds the **runtime** asset as well as the compile-time one. With the
  pipeline's reference private and nothing else changed, `harness.deps.json` carried no `PdfPig`
  entry and no `UglyToad.*` assembly reached `bin/`, at a **clean** build — so FS-13 §7's `score`
  verb would have thrown `FileNotFoundException` the first time a real run reached step 5. **The
  build is what says nothing; a test does say it,** and knowing which is which is the useful part:
  `Rendlio.Harness.Cli.Tests/PdfReaderReachabilityTests.The_reader_resolves_at_run_time_in_this_binarys_graph`
  drives a real extraction from inside the binary's own graph, and it fails
  `FileNotFoundException: Could not load file or assembly 'UglyToad.PdfPig'` — measured by removing
  the declaration, not predicted. That row predates this amendment and was written for exactly this
  hazard while it was still hypothetical; RE-1099 made it the row that holds a live arrangement.
  `tests/Rendlio.Harness.Cli` therefore declares `PdfPig` itself: the binary that loads the reader
  is the one that names it. That declaration is what keeps the three remaining transitive harness
  directories on the row, so the list is unchanged at six.
- **RE-624's "one closure asserted once" no longer holds, and its replacement is not a copy of it.**
  That reasoning was right while the two scopes were the same *set*; they are two sets now, and
  asserting them as one would assert something false. `Adr012RasteriserPinTests` computes each
  package's closure from the projects that **declare** it — honouring `PrivateAssets` — and adds
  the relation between them: the reader's closure must be a strict subset of the rasteriser's, and
  must lie wholly inside `tests/Rendlio.Harness*`. Removing the `PrivateAssets` reddens it, and so
  does removing the engine-side edge; neither can happen quietly, which is what the single row used
  to buy and this pair keeps.

The pins and the policy rows land with this ADR and ahead of any consuming code, so the licence gate
never sees an un-attested package. The `PackageReference` itself lands with the FS-13 §3 steps 1–3
change; until then these are pins nothing resolves, exactly as `PdfPig` has been since ADR-007.

**5.1.1 and not the latest 5.4.0, and that is the whole of the version decision.** `PDFtoImage` takes
SkiaSharp as a hard dependency on every target framework, and this repo already ships SkiaSharp
**3.119.0** to the engine (`src/Rendlio.Text`, `src/Rendlio.Render.Png`). Under
`CentralPackageTransitivePinningEnabled` there is one SkiaSharp version for the whole tree, so the
rasteriser's floor is not a harness-local matter — it dictates the engine's:

| `PDFtoImage` | needs SkiaSharp | pdfium natives | effect on this tree |
|---|---|---|---|
| 5.1.0 | `>= 3.119.0` | 137.0.7149 | none; superseded by 5.1.1 |
| **5.1.1** | **`>= 3.119.0`** | **139.0.7215** | **none — satisfied by the pin already in the tree** |
| 5.2.0 | `>= 3.119.1` | 139.0.7215 | patch bump to the engine's SkiaSharp |
| 5.2.1 | `>= 3.119.2` | 147.0.7690 | patch bump to the engine's SkiaSharp |
| 5.3.0 / 5.4.0 | `>= 4.150.1` | 152.0.7961 | **major** bump of a shipping engine dependency |

5.1.1 is the newest release whose graph the existing engine pin already satisfies. Taking 5.3.0+ would
let a *test-only* rasteriser force a SkiaSharp **3.x → 4.x** major bump on *shipping* code; even 5.2.x
rewrites the locked graph of three `src/` projects (`Rendlio.Cli`, `Rendlio.Engine`, `Rendlio.Text`)
whose PNG output is pixel-golden-tested. Neither belongs in a licence decision. Moving off 5.1.1 is a
change to the engine's SkiaSharp, reviewed on its own evidence and with the goldens re-read.

The cost of 5.1.1 is that its non-browser dependency group is not yet split, so it also drags in
`SkiaSharp.NativeAssets.WebAssembly` and `Sungaila.PDFium.BlazorWebAssembly` — a **second, older
pdfium build** (134.0.6982). Both are inert on the win/linux desktop RIDs the harness runs on, both
are attested below, and both disappear at 5.2.1, which splits the browser target framework out. That
is a reason to revisit, not a reason to bump today.

## What is actually in the package — method

OPEN-1 asks for the artefacts in *the package we pin*, not for pdfium's upstream documentation. Every
row below was read from a downloaded `.nupkg` or from a shipped binary, and the probe that produced it
is published here — the Consequences section makes this table the thing to re-read at every pdfium
bump, and a table the next reader cannot re-derive is the FS-00 §5 licence record reduced back to one
person's memory.

**The three images do not retain the same evidence, so no single probe enumerates the set.**

- **`osx-x64/libpdfium.dylib` keeps the linker's debug map** — one entry per object file and static
  archive member linked in, 480 distinct paths under `out/obj/`. That is an object-level enumeration
  and it is the strongest evidence here: `out/obj/third_party/<component>` names the vendored
  components directly, and the only top-level object directories are `core`, `fpdfsdk`, `fxjs`,
  `third_party` and `buildtools` — pdfium standalone plus its vendored tree, and nothing else.
- **`linux-x64/libpdfium.so` is stripped of that map.** It retains exactly three `third_party/…`
  assertion paths — `libc++`, `libc++abi`, `libjpeg_turbo` — and otherwise identifies components by
  their own string tables and by mangled RTTI type names.
- **`win-x64/pdfium.dll` retains `..\third_party\…` with backslashes**, two of them (`libc++` and
  `abseil-cpp`), so a probe for `third_party/` returns 0 on that image: the PE is not stripped of
  those paths, it writes them the other way round. Everything else there is a string probe.

So the method is the Mach-O object list plus a per-component probe run against all three images, with
`libpng`, HarfBuzz, Chromium `base` and PartitionAlloc as negative controls. The two halves agree
component for component: the eight `out/obj/third_party/*` directories plus the two `libc++` archives
(one row between them) are exactly the nine non-pdfium rows of the licence table below.

Counts are `grep -aoF` occurrences over the whole file — no `strings`, so no binutils dependency and
no question about which sections were scanned. They are counts for *these* images and will move at any
bump; the present/absent marks are the load-bearing part.

```bash
for rid in linux win32 macos; do
  id=bblanchon.pdfium.$rid; ver=139.0.7215
  curl -sLO "https://api.nuget.org/v3-flatcontainer/$id/$ver/$id.$ver.nupkg"
  unzip -oq "$id.$ver.nupkg" -d "$rid"
done
curl -sLO https://api.nuget.org/v3-flatcontainer/pdftoimage/5.1.1/pdftoimage.5.1.1.nupkg
unzip -oq pdftoimage.5.1.1.nupkg -d pdftoimage-5.1.1   # PDFtoImage.nuspec carries the NuGet graph
lin=linux/runtimes/linux-x64/native/libpdfium.so
win=win32/runtimes/win-x64/native/pdfium.dll
mac=macos/runtimes/osx-x64/native/libpdfium.dylib

grep -ao 'out/obj/third_party/[A-Za-z0-9_+.-]*' "$mac" | sort | uniq -c   # the object-level list
grep -ao 'out/obj/[A-Za-z0-9_+./-]*' "$mac" | sort -u | wc -l             # 480 distinct objects
grep -ao 'out/obj/[A-Za-z0-9_+.-]*/' "$mac" | cut -d/ -f3 | sort | uniq -c

for probe in FPDF_ FREETYPE_PROPERTIES third_party/libjpeg_turbo 'libjpeg-turbo version' opj_ \
             'incorrect header check' ucnv_ cmsCreateTransform agg_ absl 'libc++' \
             libpng png_ harfbuzz partition_alloc PartitionRoot base/logging NOTREACHED; do
  printf '%-30s' "$probe"
  for f in "$lin" "$win" "$mac"; do printf ' %6d' "$(grep -aoF -e "$probe" "$f" | wc -l)"; done
  echo
done
```

| Component | Probe (the count is the first one, unless the cell says otherwise) | lin | win | mac | Mach-O object directory |
|---|---|--:|--:|--:|---|
| pdfium core | `FPDF_`, `CPDF_` | 255 | 112 | 146 | `core/*`, `fpdfsdk/*`, `fxjs/*` |
| FreeType | `FREETYPE_PROPERTIES`, `hinting-engine`, `no-stem-darkening` | 1 | 1 | 1 | `third_party/fx_freetype` ×17 |
| libjpeg-turbo 3.1.0 | `third_party/libjpeg_turbo`; on the PE `libjpeg-turbo version` (→ `3.1.0 (build`) | 27 | 1 | 78 | `third_party/libjpeg_turbo` ×50 |
| OpenJPEG | `opj_` | 260 | 26 | 261 | `third_party/fx_libopenjpeg` ×20 |
| zlib | `incorrect header check` (`adler32` is 5 / 0 / 8) | 1 | 1 | 1 | `third_party/zlib` ×13 |
| ICU | `ucnv_`, `ubidi_` — ELF only; the Mach-O carries the objects, not the strings | 13 | 0 | 0 | `third_party/icu` ×2, `libicuuc.a(icuuc_private/ucase.o)` |
| Little CMS | `cmsCreateTransform` | 2 | 0 | 2 | `third_party/fx_lcms2` ×21 |
| AGG | `agg_` | 9 | 0 | 18 | `third_party/fx_agg` ×5 |
| Abseil | `absl` (mangled `…4absl…` on the ELF; `abseil` inside the PE's assertion paths) | 51 | 2 | 61 | `third_party/abseil-cpp` ×4 |
| LLVM `libc++` / `libc++abi` | `libc++` | 54 | 51 | 162 | `buildtools/third_party/libc++{,abi}.a` |
| `libpng` — **absent** | `libpng`, `png_` | 0 | 0 | 0 | — |
| HarfBuzz — **absent** | `harfbuzz`, `hb_buffer` | 0 | 0 | 0 | — |
| Chromium `base` / `build` — **absent** | `base/logging`, `base::internal`, `NOTREACHED`, `DCHECK` | 0 | 0 | 0 | — |
| PartitionAlloc — **absent** | `partition_alloc`, `PartitionRoot`, `partition_page` | 0 | 0 | 0 | — |

Three probes not to reach for, because each reads clean or dirty when it is not:

- `icu` on its own matches inside **`perpendicular`**, which the Adobe glyph-name tables carry: it
  reports 2 hits on a PE holding no ICU at all. Use `ucnv_`/`ubidi_`, or the Mach-O object list.
- `PartitionAlloc` returns **109** on the ELF and 104 on the Mach-O, and every hit is pdfium's own
  `FxPartitionAllocAllocator` type name inside a mangled RTTI string
  (`…25FxPartitionAllocAllocatorIh…`). PartitionAlloc's own strings are 0 in all three images and no
  `partition_alloc` object appears in the Mach-O list — the wrapper type keeps its name whether or
  not that allocator was compiled in.
- `chromium` returns 102 on the ELF, all of them either the clang/LLD version banner
  (`chromium.googlesource.com/…/llvm-project`) or libjpeg-turbo's renamed `chromium_jpeg_*` entry
  points. Neither is Chromium `base`.

All three images are built from one `pdfium-binaries` commit
(`c2d9784c571386d4bbb0581377fb3c8c4ef3aa69`) against one pdfium revision, so the component set is the
**union** of the columns: a `–` is a difference in what an image retained, not a smaller build.
FreeType is the clearest case — present in all three, but on the PE only its module-property strings
survive, every `FT_*` symbol name having gone.

## The NuGet chain

`PDFtoImage` 5.1.1, target framework `net9.0` (the group a `net10.0` project resolves), pulls:

| Package | Version | Licence | Read from | New row |
|---|---|---|---|---|
| `PDFtoImage` | 5.1.1 | `MIT` | nuspec `license type=expression`; repo `sungaila/PDFtoImage` @ `9a38ef59` | yes |
| `bblanchon.PDFium.Win32` | 139.0.7215 | `Apache-2.0` | nuspec `license type=expression` | yes |
| `bblanchon.PDFium.Linux` | 139.0.7215 | `Apache-2.0` | nuspec `license type=expression` | yes |
| `bblanchon.PDFium.macOS` | 139.0.7215 | `Apache-2.0` | nuspec `license type=expression` | yes |
| `Sungaila.PDFium.BlazorWebAssembly` | 134.0.6982 | `Apache-2.0` | nuspec `license type=expression` | yes |
| `SkiaSharp.NativeAssets.WebAssembly` | 3.119.0 | `MIT` | nuspec `license type=expression` | yes |
| `SkiaSharp` | 3.119.0 | `MIT` | already pinned and attested | no |
| `SkiaSharp.NativeAssets.Linux.NoDependencies` | 3.119.0 | `MIT` | already pinned and attested | no |
| `SkiaSharp.NativeAssets.Win32` / `.macOS` | 3.119.0 | `MIT` | already attested (transitive via SkiaSharp) | no |

The three `bblanchon.PDFium.*` packages declare `Apache-2.0`, and **that expression describes the
build scripts, not the code inside the binary.** It is the packager's own licence
(`Copyright © Benoît Blanchon 2017-2025`). The binary is upstream pdfium plus its vendored third
party, which is the table the next section exists for — a gate that read only the nuspec would call
this chain "Apache-2.0" and stop.

## Per-component licence table — what is compiled into the shipped natives

`win` = `runtimes/win-x64/native/pdfium.dll`, `lin` = `runtimes/linux-x64/native/libpdfium.so`,
`mac` = `runtimes/osx-x64/native/libpdfium.dylib`, all from the 139.0.7215 packages. A mark says the
component was **identified in that image** by the probe the method section publishes for it; `–` says
it was not identifiable there, which — one commit building all three — is an evidence-retention
difference, not a smaller build. **The licence union is over the whole table, not per image.**

| Component | win | lin | mac | Licence | Attribution / redistribution duty | Where discharged |
|---|:--:|:--:|:--:|---|---|---|
| pdfium core (The PDFium Authors; original code Foxit Software Inc.) | yes | yes | yes | `BSD-3-Clause` **and** `Apache-2.0` | binary redistribution must reproduce the copyright notice, the conditions and the disclaimer in accompanying materials; no endorsement use of the name | not triggered — see "Do we owe anything today" |
| FreeType | yes | yes | yes | `FTL` (BSD-style) or `GPL-2.0`, dual; pdfium takes FTL | FTL requires crediting "The FreeType Project" in the documentation of any distributed binary | not triggered |
| libjpeg-turbo 3.1.0 (version string read from the binary) | yes | yes | yes | `IJG` + `BSD-3-Clause` + `Zlib` | notice + conditions reproduced on binary redistribution | not triggered |
| OpenJPEG | yes | yes | yes | `BSD-2-Clause` | notice + conditions reproduced on binary redistribution | not triggered |
| zlib | yes | yes | yes | `Zlib` | may not misrepresent origin; altered sources must be marked; notice not to be removed | not triggered |
| ICU (`ucnv_*`/`ubidi_*` on the ELF; `libicuuc.a` in the Mach-O object list) | – | yes | yes | `Unicode-3.0` (ICU licence) | permission notice reproduced in documentation of distributions | not triggered |
| Little CMS (`lcms2`; probe `cmsCreateTransform` — the literal `lcms2` fires on the Mach-O only) | – | yes | yes | `MIT` | copyright + permission notice in all copies | not triggered |
| Anti-Grain Geometry (AGG 2.4, as vendored by pdfium) | – | yes | yes | permissive AGG (BSD-style) | notice retained | not triggered |
| Abseil | yes | yes | yes | `Apache-2.0` | §4: pass on the licence, mark modified files, keep notices, carry `NOTICE` if present | not triggered |
| LLVM `libc++` / `libc++abi` | yes | yes | yes | `Apache-2.0 WITH LLVM-exception` | Apache §4, relaxed by the LLVM exception for object-code redistribution | not triggered |

**Probed for and not present in 139.0.7215:** `libpng`, HarfBuzz, Chromium `base` / `build` and
PartitionAlloc. The first two are plainly absent. The last two are the two traps the method section
names: every probe specific to either returns 0 in all three images and neither has an object in the
Mach-O list, while the strings that suggested them are pdfium's own allocator *wrapper* type name and
the clang banner. Both would be `BSD-3-Clause` if they were there — the grant the pdfium core row
already carries — so their absence removes no duty from the union and their presence would add none.

**No `GPL`, `LGPL` or `MPL` notice text appears in any of the three binaries** — `GNU General Public
License`, `GNU Lesser General Public`, `Mozilla Public License`, `LGPL` and `GPLv` each return 0 on
all three. That also corroborates the FreeType row: the `GPL-2.0` branch of its dual licence would
have brought its text along. Nothing here is outside `allowedLicences`
(`Apache-2.0`, `BSD-2-Clause`, `BSD-3-Clause`, `MIT`, `OFL-1.1`) except the component-level
`Unicode-3.0`, `Zlib`, `IJG` and `FTL` terms, which are permissive notice-only licences with no
copyleft and no field-of-use restriction, reachable only inside a binary we do not redistribute.

## The attribution gap, recorded because it is real

The pdfium public headers shipped in every `bblanchon.PDFium.*` package say:

```c
// Copyright 2014 The PDFium Authors
// Use of this source code is governed by a BSD-style license that can be
// found in the LICENSE file.
```

**There is no LICENSE file in the package.** All three were searched for any file matching
`licen|notice|copying|third`: none exists, the 18 KB `README.md` contains no licence line, and no
BSD-3 or Apache notice text is embedded in the binaries either. So the upstream packages do not
discharge their own attribution duty, and anyone who *does* redistribute these binaries inherits it
undischarged. The text that would have to be reproduced is pdfium's `LICENSE` — a BSD-3-Clause grant
for The PDFium Authors followed by the full Apache-2.0 text.

### Do we owe anything today

No, and the reason is the scope, not the licences. Every duty above is a duty of **redistribution**.

**Restated 2026-11-19 (RE-1047), because the graph moved and the old wording described a graph that
no longer exists.** This ADR originally rested the answer on two facts about one project: the
rasteriser lived in `tests/Rendlio.Harness`, and *nothing had a `ProjectReference` to it*. FS-13 §7's
`score` verb is specified to run §3 steps 1–6 and could not reach step 1–3 code sitting in an xUnit
assembly, so the pipeline was lifted into `tests/Rendlio.Harness.Pipeline` — a library `harness`
references. pdfium is in more than one graph now, and "nothing references it" is no longer the
sentence to check. The conclusion is unchanged; the argument is the closure instead of the absence:

- **The closure is eight projects, and it is closed.** `tests/Rendlio.Harness.Pipeline` holds the
  `PackageReference`; `tests/Rendlio.Harness` (its suite), `tests/Rendlio.Harness.Cli` (the
  `harness` binary), `tests/Rendlio.Harness.Cli.Tests`, `tests/Rendlio.Harness.OracleRunner`,
  `tests/Rendlio.Harness.OracleRunner.Tests`, `tests/Rendlio.Harness.RealWorkbooks` and — since
  RE-1099 — `tests/Rendlio.Render.Png.Tests` reach it transitively. Those eight are exactly the
  `projects` list of all six pdfium ids in `spec/dependency-policy.json`, so a ninth referrer is a
  DEP008 failure on its first restore rather than a silent widening. `PdfPig`'s row is **seven** of the
  eight and is measured separately; the amendment above says why.
- **Every one of the eight sets `IsPackable=false`**, and the repo default in `Directory.Build.props`
  is `IsPackable=false` anyway, so none is in a `Rendlio.Sheets` / `Rendlio.Sheets.Tool` package.
  That is now the load-bearing half, and it is the half that was always doing the work: a referrer
  matters only if it *ships*.
- **The closure contains no `src/**` project, and every engine edge inside it points outward.**
  `tests/Rendlio.Harness.Cli` references `src/Rendlio.Ooxml` (FS-13 §1.5 step 2's intake screen) and
  `tests/Rendlio.Render.Png.Tests` references `src/Rendlio.Ir` and `src/Rendlio.Render.Png` (it is
  that emitter's own suite), so in both cases the engine is a *dependency* of a closure member and
  never a referrer of one — pdfium cannot travel those edges. The direction is the whole of the
  argument: a `src/**` project that referenced a closure member would put pdfium in a shipped
  graph, and none does. `tests/Rendlio.Harness` still references no engine project at all, and
  `RendlioSheetsCli.Binary()` locates the built CLI by walking its own output path rather than taking
  a build-order `ProjectReference`, which would have put the engine in that assembly's graph one hop
  out.
- Four test projects consume harness *source* rather than referencing it, and still do:
  `Rendlio.Engine.Tests`, `Rendlio.NumberFormats.Tests` and `Rendlio.Ooxml.Tests` through
  `<Using Include="Rendlio.Harness" />` alongside a linked `<Compile Include="..\Rendlio.Harness\…" />`, and `Rendlio.Text.Tests` through
  the linked `<Compile>` alone. A linked source file puts no package in the referrer's graph.
- It is in no CLI publish, no `ghcr.io/rendlio/sheets` image layer, and no release archive.

**Extended 2026-11-21 (RE-624) to `PdfPig`, by the same three bullets and for one reason: they do
not mention pdfium.** The closure is a property of the reference *graph*, and the bullets hold for
whichever package sits at its root — `tests/Rendlio.Harness.Pipeline` holds the reference,
`tests/Rendlio.Harness`, `tests/Rendlio.Harness.Cli` and `tests/Rendlio.Harness.RealWorkbooks` name it
too, the remaining three reach one
of those transitively, every one is `IsPackable=false`, none is under `src/**`, and the single
engine edge inside points outward. (Seven directories, not the rasteriser's eight: RE-1099's
amendment above records why the reader stops short of the engine test project, and the third bullet
is the reason it is a *tightening* rather than a gap — a smaller closure can only make a
redistribution duty less reachable.) So the answer for the FS-13 §3 step 4/5 PDF reader is the
answer above, unchanged: its Apache-2.0 attribution duty is a duty of redistribution, and this repo
distributes nothing that contains it. The reader is also the *easy* case of the two: pure managed,
no native assets, one licence, one component — so it adds no row to the per-component table above
and, if the day ever comes that a shipped artefact carries it, its whole duty is one Apache-2.0
notice rather than the nine-notice bill the natives carry. What would make it a bill is the same
event either way: a packable project joining the closure.

`Adr012RasteriserPinTests` in `tests/Rendlio.Cli.Tests` computes those closures from the project
files and holds them against the policy list and against `IsPackable`, so neither half of this
paragraph is prose a reader has to take on trust. Since RE-1099 it measures **two** closures rather
than one: the six pdfium ids against the eight directories that resolve `PDFtoImage`, and `PdfPig`
against the seven that resolve it. Each closure is rooted at the projects that *declare* its package
and honours `PrivateAssets`, so the split is read off the same csproj files the build reads; and
the two are tied together by a subset assertion, so neither the private reference nor the
engine-side edge can be removed without a red test.

pdfium reaches a developer's machine and a CI runner and stops there, which is use, not distribution.
**The moment that changes — a pdfium native inside any shipped artefact — the table above becomes a
bill:** a `licenses/` file carrying pdfium's `LICENSE`, the FreeType credit, and the notices for
libjpeg-turbo, OpenJPEG, zlib, ICU, lcms2, AGG, Abseil and `libc++`, discharged the way ADR-011
discharges the OFL for Carlito and Caladea. That move needs its own ADR; this one does not authorise it.

## Alternatives considered

- **`PDFtoImage` 5.4.0 (latest).** Rejected: forces SkiaSharp 4.150.1 across the tree, so a
  harness-only test dependency would perform a major-version bump on a shipping engine dependency.
  Licence-clean — the objection is coupling, and it is decisive.
- **A pinned pdfium we build ourselves, shelled out to** (OPEN-1's own fallback, on the veraPDF
  precedent "invoked as an external process, never referenced, never shipped"). Rejected: it buys
  nothing here. It is the same BSD-3-Clause code with the same duties, and it trades a pinned,
  hash-verified NuGet artefact for a build we would have to reproduce on three platforms. Kept as
  the answer if the natives ever have to enter a shipped artefact, since an external process keeps
  them out of the package.
- **SkiaSharp alone.** Not an option, and FS-13 says so verbatim: Skia does not parse PDF. It is in
  this chain as `PDFtoImage`'s bitmap and encoding layer only — pdfium does every bit of the parsing
  and rendering.
- **P/Invoking `bblanchon.PDFium.*` directly, without `PDFtoImage`.** Viable, and it would drop the
  SkiaSharp coupling and the two browser packages outright. Rejected for now: FS-13 §3 step 2 names
  `PDFtoImage`, and hand-written interop over `FPDF_*` is code this decision is not allowed to write.
  It is the first thing to reach for if the SkiaSharp floor ever becomes painful.

## Consequences

- Six pins and six policy rows enter the tree with no code. Nothing resolves them yet, so no
  `packages.lock.json` changes and `tests/Rendlio.Harness` still restores exactly as before. The
  licence gate's pin path covers them from this commit (DEP003/DEP004/DEP005/DEP006); the nuspec
  cross-check (DEP011/DEP013) starts applying when the `PackageReference` lands and they resolve.
- The native versions are now pinned centrally rather than inherited from `PDFtoImage`'s floor, so a
  pdfium bump is a visible one-line diff in `Directory.Packages.props` and cannot arrive silently.
- Rasterisation stays reproducible only as far as the pin does: a pdfium bump can move antialiasing
  by a pixel and is a corpus-wide re-baseline of FS-13's diff pipeline, never a routine dependency
  update. That is why the natives are pinned exactly and not by range.
- A project that references the rasteriser's project joins the closure, and that is a licence edit
  rather than a build detail: it needs a `projects` row for the **six** pdfium ids or the gate fails
  it with DEP008, and it must be `IsPackable=false` or the whole duty table goes live. Whether it
  also needs `PdfPig`'s row is now a separate question with a separate answer — that reference is
  `PrivateAssets="all"`, so a new referrer gets the rasteriser and not the reader unless it names
  the reader itself, which outside `tests/Rendlio.Harness*` would falsify FS-12 §15.6 and is
  therefore a change to that clause before it is a change to a csproj. RE-1047 and RE-1099 are the
  two worked examples — a lift that took the row from one directory to six, and an engine-side
  consumer that took it to seven while holding the reader at six.
  `tests/Rendlio.Harness` itself is still referenced by nothing and still references no
  engine project, so neither of the two reasons that project was fenced has been spent.
- **Amended 2026-11-21 (RE-624): this ADR's closure is now the scope of a package it did not
  introduce.** `PdfPig` is ADR-007's decision and keeps its own version pin, its own evidence line
  and its own licence; what it takes from here is the `projects` list and the argument for it. The
  practical consequence is that a reader of ADR-007 has to come here for the scope — noted in that
  direction because the alternative was a second copy of this paragraph that nothing would keep
  true. **RE-1099 kept the argument and separated the lists:** the two rows no longer move together,
  because an engine test project needs the rasteriser and must not get the reader, so
  `Adr012RasteriserPinTests` measures each package against the closure of the projects that declare
  it instead of both against one walk. Widening the rasteriser's closure is an edit in six policy
  rows; widening the reader's is a seventh edit that FS-12 §15.6 has to authorise first. The
  lock files said how small RE-624's graph change was: `PdfPig` 0.1.15 has no `dependencies` block
  at all, so the five files where it newly resolved gained **one** entry each — `Direct` in
  `tests/Rendlio.Harness.Pipeline`, `CentralTransitive` in its four referrers — and
  `tests/Rendlio.Harness`, which already had it `Direct`, gained only the edge on the project row.
  **RE-1099 moved one of those five and no others:** `tests/Rendlio.Harness.Cli` went
  `CentralTransitive` → `Direct`, because the pipeline's reference is now private and the binary
  that loads the reader has to name it. The row is still six directories; the entry types are three
  `Direct` (`tests/Rendlio.Harness`, `…Pipeline`, `…Cli`) and three `CentralTransitive`
  (`…Cli.Tests`, `…OracleRunner`, `…OracleRunner.Tests`). Nothing platform-specific rides in,
  because there are no native assets to ride in.
