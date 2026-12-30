# ADR-022: What the downloads contain

**Status:** accepted · 2026-12-30 · RE-1911 (RE-1127, RE-921)
**Context:** FS-00 §5 (dependency licences), FS-12 §15 (supply chain), ADR-006 (the list of components),
ADR-007 (the licence gate), ADR-012 (the same question for a library that is not shipped)

A download is the tool package, one of the four archives or the container image. Until now three things were
said about them that nobody had read out of the files: that the SkiaSharp and HarfBuzzSharp libraries are MIT,
that the assemblies beside the engine belong to it, and that the list of components names what is shipped.
All three were read out of the published 1.0.2 and out of the restored packages on 2026-12-30.

## Is the LGPL part in the Skia libraries? No

Both package families ship one `THIRD-PARTY-NOTICES.txt`. It names 21 projects, and one of them,
libmicrohttpd, is under the LGPL 2.1, which FS-00 §5 bans. It is in none of the 30 library files the packages
carry (3 for Windows, 11 for Linux and one for macOS with two architectures, for each of the two libraries).
Three things say so, and each would be enough:

1. **It could not work there.** libmicrohttpd is an HTTP server. None of the 32 images imports `socket`,
   `bind`, `listen`, `accept` or `recv`, and no Windows one imports `ws2_32.dll`, which its own build file asks
   for. libSkiaSharp imports 116 to 443 functions, libHarfBuzzSharp 47 to 83; all of them were read.
2. **It leaves no trace.** `microhttpd` and `HTTP/1.1` are in no image.
3. **Nothing builds it.** The packages name the commit they were built from (mono/SkiaSharp `64f24b1c`, with
   mono/skia `30abf4a0`). There, only Skia's debugging tools use libmicrohttpd, inside
   `if (skia_enable_tools)`, and the build passes `skia_enable_tools=false`.

The other tri-licensed code the notices name, Mozilla's GIF reader and a header of zlib, is not there either:
that Skia has no such reader (Wuffs reads GIF), and its zlib has no `mozzconf.h`.

## What is compiled in

`-` means that it is not there. Where a text proves it, the text is in `spec/dependency-policy.json`.

| Part | Licence | Windows | Linux | macOS | Named in the package's notices |
|---|---|:-:|:-:|:-:|:-:|
| **libSkiaSharp 3.119.0** | | | | | |
| Skia, milestone 119 | BSD-3-Clause | yes | yes | yes | yes |
| Adobe DNG SDK 1.4.0 | Adobe's own | yes | yes | yes | yes |
| D3D12 Memory Allocator 2.0.0-development | MIT | yes | - | - | **no** |
| expat 2.6.4 | MIT | yes | - | yes | yes |
| FreeType 2.13.3 | FTL | - | yes | - | yes |
| libgcc and libstdc++ | GPL-3.0 with the GCC exception 3.1 | - | yes | - | **no** |
| libjpeg-turbo 2.1.5.1 | IJG, BSD-3-Clause and Zlib | yes | yes | yes | yes |
| libpng 1.6.44 | libpng-2.0 | yes | yes | yes | yes |
| libwebp 1.3.2 | BSD-3-Clause | yes | yes | yes | yes |
| LLVM compiler-rt | Apache-2.0 with the LLVM exception | - | - | yes | **no** |
| Microsoft C and C++ runtime | Microsoft's own, closed source | yes | - | - | **no** |
| piex | Apache-2.0 | yes | yes | yes | yes |
| SPIRV-Cross | MIT, out of `Apache-2.0 OR MIT` | yes | - | - | **no** |
| Vulkan Memory Allocator 3.2.1 | MIT | yes | yes | - | **no** |
| Wuffs 0.3.3 | Apache-2.0 | yes | yes | yes | **no** |
| zlib 1.2.13.1 | Zlib | yes | yes | yes | yes |
| **libHarfBuzzSharp 8.3.1.1** | | | | | |
| HarfBuzz 8.3.1 | MIT-Modern-Variant | yes | yes | yes | yes |
| libgcc and libstdc++ | GPL-3.0 with the GCC exception 3.1 | - | yes | - | **no** |
| Microsoft C and C++ runtime | Microsoft's own, closed source | yes | - | - | **no** |

In neither library, although the notices name them: ANGLE, etc1, gif, ICU, imgui, jsoncpp, libmicrohttpd, sdl,
sfntly, SPIR-V Headers and SPIR-V Tools. HarfBuzz is in its own library only.

How each cell was read: the texts in the policy, over every image; versions from the text in the library where
there is one (libpng, zlib, libjpeg-turbo, HarfBuzz) and otherwise from the source at the commit Skia's `DEPS`
names. The two allocators leave no text of their own, so for them the build files are the only evidence, and
the policy says so. expat is absent on Linux because the linker drops what nothing calls: its error messages
and its XML namespace are in the Windows and macOS images and in no Linux one.

Three of the parts come from the compilers and not from Skia. The Linux builds pass `-static-libstdc++` and
`-static-libgcc`. The Windows ones pass `/MT`: none of the six files imports `VCRUNTIME140.dll`, `MSVCP140.dll`
or an `api-ms-win-crt-*`, and `CorExitProcess`, which only that runtime asks for, is in all six and in no other
image. Of compiler-rt only the check of the system's version is there, in the x64 half of the macOS library.

## The nine licences that are not on the list

FS-00 §5 allows MIT, Apache-2.0, BSD, OFL, CC0 and `Unicode-3.0`. Nine licences in the table are none of these,
and all nine are in 1.0.2. None is share-alike towards this product:

- **FTL, IJG, libpng-2.0, Zlib and MIT-Modern-Variant** ask that a notice stays with the copy. It does:
  `licenses/SkiaSharp-HarfBuzzSharp-THIRD-PARTY-NOTICES.txt` is in every download.
- **The GCC runtime** is GPL code with an exception written for exactly this case: a program compiled with GCC
  may be passed on under any terms. Without the exception it would be banned, and the gate still bans it then.
- **compiler-rt** is Apache-2.0, which is on the list, with an exception that takes duties away for what a
  compiler puts into a program.
- **The Microsoft C and C++ runtime** is closed source, which FS-00 §5 bans for libraries we would choose. Here
  it is what every program built with that compiler and `/MT` holds; Microsoft links it in and publishes the
  package itself, and [its guide](https://learn.microsoft.com/en-us/cpp/windows/deployment-in-visual-cpp) names
  static linking as one of three ways to bring the runtime with a program. We found no clause of a licence that
  says so in as many words.
- **Adobe's licence for the DNG SDK** allows use, change, passing on and sublicensing without a fee. Its clause
  5 is unusual: whoever distributes the software in a commercial product agrees to answer for claims against
  Adobe that arise from that. The engine decodes every picture itself and gives none to Skia's readers, and
  the code is in the library all the same.

So the rule becomes: a part inside a prebuilt library may be under a licence outside the list only if the policy
names the part and says why it is there. A plain GPL, AGPL or LGPL part fails whatever is written beside it.
Staying strictly inside the list would mean building Skia ourselves, without the raw reader and with other
runtimes. That is possible, and nothing here needs it today.

## What was in the downloads and did not belong there

**Six Microsoft fonts.** PDFsharp's package holds nine assemblies. One of them, `PdfSharp.WPFonts.dll`, embeds
six faces of Segoe WP, and the licence text inside each allows it only as part of the Microsoft product it came
with. A second, `PdfSharp.Snippets.dll`, embeds two more fonts. The engine uses three of the nine
(`PdfSharp`, `PdfSharp.Shared`, `PdfSharp.System`); 1.0.0, 1.0.1 and 1.0.2 carried all nine.

`src/Rendlio.Cli` now leaves out the other six, and with them five packages that nothing left refers to:
`Microsoft.Extensions.DependencyInjection`, `.Logging`, `.Options`, `.Primitives` and
`System.Security.Cryptography.Pkcs`. Measured with one build packed both ways: the 283 workbooks under `spec/`,
converted to PDF and to PDF/A, give the same 486 documents byte for byte, and the same reports but for the
timings. A test packs the tool and fails on any assembly that nothing in the package refers to.

**Libraries for other systems in the container image.** The image is for linux/amd64 and held the native
libraries of 14 more platforms. Its build now keeps the one.

## The list of components

1.0.2's list had 190 entries, and 53 of them named something that is in no download:

- one package, `System.Diagnostics.DiagnosticSource`, which only the `net8.0` build of the library uses;
- six files that only tests use: four font licences and Unicode's line-breaking test with its licence;
- 46 of the 133 crates of the formula library: crates for other platforms, and crates that only run while the
  library is built. ADR-019 had already separated what links from what the lock file resolves; the two agree on
  the 87 that are left, and every crate a published library names in its own messages is among them.

It also left out what is inside the prebuilt libraries, the Rust standard library, the .NET runtime of the
self-contained archives, and the .NET and the Linux system of the container image.

`licence-gate sbom-merge --package <nupkg>` now cuts the list to the finished tool package: a package counts when
its `.deps.json` gives it a file, a vendored file when its SHA-256 is in the package or embedded in one of its
assemblies. The build's list, which is for this repository and not for a user, still covers everything that is
resolved. What only some downloads carry is said of those:

- each self-contained archive has the .NET runtime of the SDK that published it;
- the container image has a .NET of its own, from Microsoft's ASP.NET image, and its version can be another one.
  The finished image is asked for it. The image it is built on is one entry with its digest, and that entry says
  that the packages of its Linux system are there and are not listed one by one;
- the formula library says for which platforms it ships and, read out of the finished image, whether the image
  holds it.

The tool package has no .NET: it runs on the one that is installed.

## What keeps this true

- `spec/dependency-policy.json`, `packagedNatives`: the table above, with the texts that prove it.
- `tools/licence-gate check` looks for those texts in the restored packages on every build. A part that appears
  or disappears is DEP019. A new version of a package, or a new package with a native library, is DEP020 until
  it has been measured.
- After a new version of SkiaSharp or HarfBuzzSharp: read the package's notices and the build files at its
  commit, look for each part's text in every library, look at what the libraries import, and correct the policy
  and the table in the same change.
