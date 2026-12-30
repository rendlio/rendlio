# `tools/recalc-shim` — building the native formula-engine shim

`native/rendlio-recalc-shim` is FS-11 §5.1's Rust `cdylib`: the thin crate Rendlio authors over the
external formula engine ADR-019 chose, exporting the stable C ABI §5.2 fixes. This directory holds
the one script that builds it, and the reasons the build looks the way it does.

`build.ps1` mirrors `tools/linux-gate/linux-gate.ps1` deliberately — same container pattern, same
read-only mount, same host-path probe — so that a reader who knows one knows both. Where it differs
from that script, it says why.

## The one-line version

```bash
pwsh -File tools/recalc-shim/build.ps1            # win-x64, into artifacts/native/win-x64/
pwsh -File tools/recalc-shim/build.ps1 -Check     # ...and cargo fmt --check + clippy -D warnings
pwsh -File tools/recalc-shim/build.ps1 -Rid all   # win-x64, linux-x64 and linux-arm64
```

`dotnet build rendlio.sln` then copies whatever is in `artifacts/native/<rid>/` into
`bin/<Configuration>/<TFM>/runtimes/<rid>/native/` — the layout FS-11 §5.3 names and the one the
.NET host's own RID probing resolves. `artifacts/` is git-ignored, so this is a local artefact and
never repo content.

## §1. Why a container

There is no Rust toolchain on the development machines and none is being added. ADR-003 settles it: Rust
components are consumed as **pre-built native libraries**, never built in-tree by the .NET loop.
So the toolchain lives in a pinned `rust:` image for the duration of one command and leaves nothing
behind but the artefact.

The checkout is mounted **read-only** and the build works from a copy made inside the container.
That is `tools/linux-gate/README.md`'s rule and it is load-bearing for the same reason: a container
that can write into the tree leaves root-owned files a later Windows gate reads, and a Linux
`target/` inside the checkout is exactly the sort of build output that turns a later `--no-build`
run into a verdict about the wrong bytes.

`CARGO_HOME` and `CARGO_TARGET_DIR` point into a **named docker volume**, never a bind mount of the
host: a bind-mounted Windows directory is the slowest filesystem the container has, and the volume
survives between runs so only a cold one pays the download and the ~2-minute compile.

The container also gets the host's **trusted root certificates** — exported to a PEM under `TEMP`
and mounted read-only at `/host-roots.pem`. That is `tools/linux-gate/linux-gate.ps1`'s hook,
copied here for a stricter need: the `rust:` image ships a *minimal* toolchain, so `-Check` always
downloads rustfmt and clippy, every cross target is a download, and cargo fetches the whole crate
graph. Where HTTPS is inspected — an enterprise proxy, or the scanning anti-virus on these boxes —
each of those is handed a certificate reissued by a root only the Windows store carries, and the
build dies `invalid peer certificate: UnknownIssuer` (rustup) or `unable to get local issuer
certificate (20)` (cargo). RE-1316 is that failure.

The script **appends** the export to the image's own bundle and points `SSL_CERT_FILE` and
`CURL_CA_BUNDLE` at the result, so the container trusts everything it already did *plus* whatever
the host does: the same interception, verified the same way, and no authority the host was not
already trusting. Three properties are deliberate. There is no flag, because a hook you have to
remember to pass fires after the failure rather than before it. On a box that inspects nothing the
bundle is inert, so CI is unaffected. And if the export fails the script says so and carries on with
the image's roots, because a machine with no readable root store should still build.

RE-1316 measured the alternative rather than assuming: `update-ca-certificates` over the same bundle
works equally well and was rejected as heavier — an `apt`-era tool and a write into the image. Worth
knowing that `rustup` is a **rustls** client while `SSL_CERT_FILE` is an OpenSSL convention; this
rustup build honours it anyway, which is a property of the pinned image tag rather than a promise of
the rustls project, and a tag bump should re-take that measurement.

## §2. Why a drive-letter path sometimes is not a path

The daemon on these boxes is Rancher Desktop's WSL2 distribution, reached over
`npipe:////./pipe/docker_engine`, and it performs **no Windows-path translation**. So
`--volume C:/Users/…:/src:ro` is refused with `invalid volume specification` before a container
exists (exit 125), and the WSL automount form `/mnt/c/Users/…` is what the daemon can resolve.

The script probes both forms rather than choosing one, and it probes on **content** — it asks the
container to `test -f /probe/native/rendlio-recalc-shim/Cargo.toml` — because the third form,
MSYS's `/c/Users/…`, is worse than refused: the spec is *accepted* and the mount comes up *empty*.
A build whose `/src` mounted empty would report a failure that says nothing about the crate.

Since RE-1316 the probe asks for the **root bundle** as well, and that is not belt-and-braces. A
*file* bind mount whose host side the daemon cannot resolve is not refused the way a bad directory
spec is: it comes up as an empty **directory**, the build script's `[ -f /host-roots.pem ]` guard
then skips in silence, and the lane dies on the certificate error the mount existed to prevent.
`TEMP` and the checkout can sit on different drives, so a form that reaches the crate has not
thereby been shown to reach the bundle. The container prints each path it could not find, and echoes
a **sentinel** before it looks, because an exit code alone cannot separate "the image would not
pull" from "the daemon refused the spec" from "the spec was accepted and the mount came up empty" —
and the last is the one this probe exists for. A form is taken only when all three answers are
right: the sentinel came back, no path reported itself missing, and the exit was zero. The sentinel
is load-bearing rather than tidy, because the one way this probe can go quietly vacuous is a
truncated `sh -c` argument list, which exits 0 having verified nothing.

One consequence to be deliberate about: a box where the **checkout** mounts and `TEMP` does not now
fails the probe on both forms and the script throws, rather than building without the host's roots.
That is the opposite of the export path above, which warns and carries on — and it is the intended
asymmetry. A bundle that cannot be mounted is the silent-skip this probe was added to remove, so it
stops the run rather than producing a build whose certificate error says nothing about `TEMP`.

## §3. Why the win-x64 library this builds is not the one that ships

ADR-019 §Cross-RID build measured every target in this image:

| Target | RID | Result |
|---|---|---|
| `x86_64-unknown-linux-gnu` | linux-x64 | OK, 235 s |
| `aarch64-unknown-linux-gnu` | linux-arm64 | OK, 260 s |
| `x86_64-pc-windows-gnu` | win-x64 (GNU ABI) | OK, 285 s |
| `x86_64-pc-windows-msvc` | win-x64 (MSVC ABI) | **FAILED** — ``linker `link.exe` not found`` |
| `aarch64-apple-darwin` | osx-arm64 | **FAILED** — ``linking with `cc` failed`` |

Both failures are linker **availability**, not compilation: `rustup target add` succeeded for all
five and every crate compiled. That is a property of building Rust on Ubuntu rather than of the
engine, and it is why ADR-019 decision 8 makes CI a matrix over three *runner operating systems*
instead of adding a cross-linking toolchain — `cargo-xwin`/`osxcross` would put the Apple SDK's own
licence question into a supply chain FS-00 §5 has no answer for.

So this script can produce a win-x64 library only through the **GNU ABI**, and ADR-019 refuses a
GNU-ABI `.dll` *for release* in as many words: "a licence ADR is the wrong place to take a
runtime-ABI risk, and win-x64 is the wrong RID to take it on."

What makes it fit for the **local loop** anyway is that this particular ABI crosses nothing a mixed
CRT would spoil. Every buffer is allocated by Rust and freed by Rust through
`rendlio_recalc_v1_free`; no `FILE*`, no `errno`, no C++ object and no caller-allocated buffer ever
crosses the boundary. The risk ADR-019 declines is real for a library that shares an allocator with
its host, and this one does not.

That distinction must not survive on trust, so the script writes an **`abi.txt`** beside each
artefact:

```
rid=win-x64
triple=x86_64-pc-windows-gnu
abi=gnu
built-by=tools/recalc-shim/build.ps1
note=GNU ABI, local loop only. CI builds the shipping win-x64 on windows-latest with the MSVC toolchain (ADR-019 decision 8).
```

It is not copied into `runtimes/`: it is a marker for whoever is looking at the directory, not a
file to publish.

## §4. Why `--locked`, and what `-Regenerate` costs

`Cargo.lock` and `cargo-licences.json` are committed, and they are the licence gate's **inputs** —
`spec/dependency-policy.json`'s `nativeComponents` entry names both by path, and `tools/licence-gate`
reads them on every build (its README §11). A build that quietly re-resolved the lock would turn a
supply-chain record into a build output, which is the failure this whole arrangement exists to make
impossible.

So every ordinary build passes `--locked`, and a build that *would* rewrite the lock fails instead.
`-Regenerate` turns that off and rewrites both files afterwards; use it when a bump is intended, and
expect the gate to demand the attestation move with it — that is DEP003 (a crate the lock resolves
and the register does not attest) doing its job, not an obstacle to route around.

The licence snapshot is written from `cargo metadata`, not from `cargo license`. It is the same
shape — `[{ "name", "version", "license" }]` — and it adds no tool to the supply chain the gate is
there to police, which is ADR-007's rule applied to the gate's own input. The rows are registry and
git packages only: a `[[package]]` with no `source` is the shim's own crate, which is Cargo's
distinction rather than a heuristic, and it is the same one `NativeComponentScanner` draws.

## §5. What the crate's own gates are

`dotnet format` reads the documents a project contains and no `.rs` file is one;
`RepoEncodingHygieneTests` sweeps for a UTF-8 BOM, Markdown trailing whitespace and the final-newline
exception, and since RE-1182 its `TextExtensions` reaches `.rs`, `.toml` and `Cargo.lock` — so a BOM
in the crate tree is caught, and layout is not.

Layout and lints are the crate's own toolchain:

```bash
cargo fmt --check                          # native/rendlio-recalc-shim/rustfmt.toml
cargo clippy --all-targets -- -D warnings
cargo test
```

`build.ps1 -Check` runs the first two, `build.ps1` always runs the third, and the `native-shim` job
in `.github/workflows/build.yml` runs all three. There is no fourth place they could disagree.

## §6. Who consumes the artefact

| Consumer | What it needs |
|---|---|
| `src/Rendlio.Recalc/Rendlio.Recalc.csproj` | globs `artifacts/native/**` into `runtimes/<rid>/native/`, and builds clean when the glob matches nothing — the ordinary state of a fresh checkout |
| `native/tests/Rendlio.Recalc.Native.Tests` (`native/native.sln`, outside `rendlio.sln`) | the library must be present; those tests FAIL rather than skip without it, which is correct inside a lane whose own gate builds it first and is never the rest of the repo's cost |
| `tools/linux-gate/linux-gate.ps1 native` | the **linux-x64** library, staged into the container's copy by `run-inside.sh` for that scope alone — the SDK image has no Rust toolchain, so `build.ps1 -Rid linux-x64` runs first |
| `.github/workflows/build.yml` | the `native-shim` job builds the two Linux RIDs, the `native-lane` job downloads them to run the suite above, and the `container-image` job builds the product image with one of them and converts a workbook in it |
| `.github/workflows/release.yml` | publishes the four RIDs into each CLI archive, the tool package and the container image, with the crate notice texts beside them |

Nothing else. `dotnet test rendlio.sln` does not reach the crate and does not need the library;
CONTRIBUTING.md's "Build & test" section says so in the one place every contributor already reads.
