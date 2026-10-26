# ADR-012 — pdfium rasterisation for the FS-13 harness: `PDFtoImage` 5.1.1, and the licence chain of the natives it pins

**Status:** accepted (`Directory.Packages.props`, `spec/dependency-policy.json`; resolves FS-13 OPEN-1)
**Context:** FS-13 §3 step 2 ("Renderer: pdfium via the PDFtoImage NuGet package … licence chain
audit is OPEN-1"), FS-13 Open-decisions OPEN-1, FS-00 §5 (every new package, including test-only,
needs an ADR + a `spec/dependency-policy.json` row), `docs/DEVELOPMENT.md` §5 ("Permissively-licensed
OSS … may be used *as dependencies* … — record it in an ADR + SBOM"), CONTRIBUTING.md ("Dependency
licences: MIT/Apache-2.0/BSD/OFL only"). Tracker: RE-606.

## Decision

**Outcome A — usable.** The FS-13 §3 step 2 rasteriser is `PDFtoImage`, pinned at **5.1.1**, scoped
`projects-only` to `tests/Rendlio.Harness`. Nothing in the chain carries a copyleft or commercial
licence; every component resolves to a licence already on the FS-00 §5 allow-list. The fallback in
OPEN-1 (a pdfium build we compile ourselves, invoked as an external process) is **not** taken.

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
row below was read from a downloaded `.nupkg` or from the shipped binary itself. To re-derive:

```bash
curl -sLO https://api.nuget.org/v3-flatcontainer/pdftoimage/5.1.1/pdftoimage.5.1.1.nupkg
unzip -o pdftoimage.5.1.1.nupkg -d pdftoimage-5.1.1   # PDFtoImage.nuspec carries the graph below
curl -sLO https://api.nuget.org/v3-flatcontainer/bblanchon.pdfium.linux/139.0.7215/bblanchon.pdfium.linux.139.0.7215.nupkg
unzip -o bblanchon.pdfium.linux.139.0.7215.nupkg -d pdfium-linux
strings pdfium-linux/runtimes/linux-x64/native/libpdfium.so | grep -o 'third_party/[a-z0-9_+-]*' | sort -u
```

The `third_party/…` build paths retained in the ELF and Mach-O images are what identifies the bundled
components; the Windows PE is stripped of them, so its column below is thinner. All three images are
built from one `pdfium-binaries` commit (`c2d9784c571386d4bbb0581377fb3c8c4ef3aa69`) against one
pdfium revision, so the component set is the union — the per-image differences are stripping
artefacts, not different builds. `libpng` and HarfBuzz were probed for and are **not** present in
139.0.7215.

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
`mac` = `runtimes/osx-x64/native/libpdfium.dylib`, all from the 139.0.7215 packages.

| Component | win | lin | mac | Licence | Attribution / redistribution duty | Where discharged |
|---|:--:|:--:|:--:|---|---|---|
| pdfium core (The PDFium Authors; original code Foxit Software Inc.) | yes | yes | yes | `BSD-3-Clause` **and** `Apache-2.0` | binary redistribution must reproduce the copyright notice, the conditions and the disclaimer in accompanying materials; no endorsement use of the name | not triggered — see "Do we owe anything today" |
| Chromium `base` / `build` | – | yes | yes | `BSD-3-Clause` | same as above | not triggered |
| PartitionAlloc (Chromium allocator) | – | yes | yes | `BSD-3-Clause` | same as above | not triggered |
| FreeType | – | yes | yes | `FTL` (BSD-style) or `GPL-2.0`, dual; pdfium takes FTL | FTL requires crediting "The FreeType Project" in the documentation of any distributed binary | not triggered |
| libjpeg-turbo 3.1.0 (version string read from the binary) | yes | yes | yes | `IJG` + `BSD-3-Clause` + `Zlib` | notice + conditions reproduced on binary redistribution | not triggered |
| OpenJPEG | yes | yes | yes | `BSD-2-Clause` | notice + conditions reproduced on binary redistribution | not triggered |
| zlib | yes | yes | yes | `Zlib` | may not misrepresent origin; altered sources must be marked; notice not to be removed | not triggered |
| ICU (`icudt` data + `ubidi_*`) | – | yes | – | `Unicode-3.0` (ICU licence) | permission notice reproduced in documentation of distributions | not triggered |
| Little CMS (`lcms2`) | – | yes | yes | `MIT` | copyright + permission notice in all copies | not triggered |
| Anti-Grain Geometry (AGG 2.4, as vendored by pdfium) | – | yes | yes | permissive AGG (BSD-style) | notice retained | not triggered |
| Abseil | yes | yes | yes | `Apache-2.0` | §4: pass on the licence, mark modified files, keep notices, carry `NOTICE` if present | not triggered |
| LLVM `libc++` / `libc++abi` | yes | yes | yes | `Apache-2.0 WITH LLVM-exception` | Apache §4, relaxed by the LLVM exception for object-code redistribution | not triggered |

**No `GPL`, `LGPL` or `MPL` notice text appears in any of the three binaries** — probed for
explicitly, all three absent. Nothing here is outside `allowedLicences`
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

No, and the reason is the scope, not the licences. Every duty above is a duty of **redistribution**:

- `tests/Rendlio.Harness` sets `IsPackable=false`, and the repo default in `Directory.Build.props` is
  `IsPackable=false` anyway, so it is in no `Rendlio.Sheets` / `Rendlio.Sheets.Tool` package.
- **No project has a `ProjectReference` to it.** The nine projects that name `Rendlio.Harness` do so
  through `<Using>` or a linked `<Compile Include="..\Rendlio.Harness\…" />`, neither of which puts a
  package in their graph. The `projects-only` restriction is therefore exact, and the gate asserts it.
- It is in no CLI publish, no `ghcr.io/rendlio/sheets` image layer, and no release archive.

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
- The harness may never be `ProjectReference`d. Doing so would pull pdfium into that project's graph,
  fail the gate with DEP008, and — if the referrer ships — turn the whole duty table live.
