# apps/converter-worker/Dockerfile — ghcr.io/rendlio/converter-worker
#
# The playground's conversion worker: the FS-16 §4/§5 host plus the `rendlio` CLI it runs as a
# child process. Internal images are named after the app (FS-00 §2); the product image is
# `ghcr.io/rendlio/sheets` and is not built here. GHCR is the registry of record — never Docker Hub.
#
# The engine reads no licence file and no licence variable; nothing in this image configures one.
#
# BUILD CONTEXT IS THE REPO ROOT, not this directory:
#
#     pwsh -File tools/recalc-shim/build.ps1 -Rid linux-x64
#     docker build -f apps/converter-worker/Dockerfile -t ghcr.io/rendlio/converter-worker:dev .
#
# The full recipe, the digest-refresh procedure and the readOnlyRootFilesystem deviation
# (B2-OPEN-2) are in README.md, "The image".
#
# BASE IMAGES ARE PINNED BY DIGEST, and the tag beside each digest is what it was pulled by, kept
# so a human can see which channel is being tracked. A floating tag would make "rebuilds
# reproducibly" untrue on someone else's Tuesday: the same commit would produce a different image
# the day Microsoft republishes 10.0.

# ┌─ WHICH CLI LANDS AT /opt/rendlio: A BUILD ARGUMENT, NOT AN EDIT (B2-20 prepared) ─────────────┐
# │ CLI_SOURCE=stub (the default, until the whole conformance suite is green on the real binary) │
# │ keeps the contract stub at /opt/rendlio, exactly as before. CLI_SOURCE=real puts the engine's │
# │ own publish there instead — the same bytes the progressive step already ships at             │
# │ /opt/rendlio-real — with nothing else in the image changing: not the path, not PATH, not the │
# │ uid, not the worker. So the release workflow can build this file on the real CLI today        │
# │ (`--build-arg CLI_SOURCE=real`, release.yml) and swap day itself is one line in              │
# │ apps-publish.yml plus deleting apps/stub-cli — never a rewrite of this stage.                 │
# │                                                                                              │
# │ RENDLIO_VERSION and SOURCE_DATE_EPOCH are the release stamps: the semver the engine publish   │
# │ carries (default: whatever the project says) and the release date (default: unset,           │
# │ so the props file's 1970-01-01 development fallback — which is what a playground image       │
# │ wants, and what a product image must never ship; release.yml passes both and checks both).   │
# └──────────────────────────────────────────────────────────────────────────────────────────────┘
ARG CLI_SOURCE=stub
ARG RENDLIO_VERSION=
ARG SOURCE_DATE_EPOCH=

# --- build stage ---
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src
ARG CLI_SOURCE
ARG RENDLIO_VERSION
ARG SOURCE_DATE_EPOCH
# Read by the root Directory.Build.props ($(RendlioReleaseDate)); an empty value is the same as an
# absent one there, so the default above changes nothing for a playground build.
ENV SOURCE_DATE_EPOCH=${SOURCE_DATE_EPOCH}

# The repo-root MSBuild files come first and the projects keep their repo-relative paths, which is
# the one deliberate departure from the bootstrap README §2 sketch (it publishes from a flat
# `/s/stub-cli/`). Those files are what make the build reproducible at all — Deterministic, the
# AnyCPU output pin, central package management, RestorePackagesWithLockFile — and MSBuild only
# finds them by walking UP from the project, so a flattened copy silently builds under SDK
# defaults instead. `.editorconfig` travels with them for the same reason: EnforceCodeStyleInBuild
# is on repo-wide and the IDE severities live there.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./

# ┌─ SWAP DAY (B2-20): THIS STAGE, AND THE TWO SETTINGS IT MADE NECESSARY ─────────────────────┐
# │ The stub is published to /out/stub-cli and the engine to /out/real-cli; the LAST step of   │
# │ this stage copies whichever CLI_SOURCE names into /out/cli, which is the directory the     │
# │ final stage puts at /opt/rendlio. So swap day is: build with CLI_SOURCE=real everywhere    │
# │ (apps-publish.yml's one `--build-arg`), then delete `apps/stub-cli`, its COPY and publish  │
# │ here, and the argument's default with it. `/opt/rendlio`, PATH, the worker host and the    │
# │ uid do not change, because the CLI lands at the path the real binary will occupy and the   │
# │ worker's invocation line (FS-16 §5 step 3) resolves `rendlio` from PATH either way —       │
# │ byte-identical against stub and real CLI.                                                  │
# │                                                                                            │
# │ What the progressive step (B2-PROG) added, and what swap day therefore also removes: the    │
# │ second publish at the end of this stage, its COPY into /opt/rendlio-real, and the two       │
# │ PLAY_CLI_* settings the final stage now pins. Both collapse back to one path. Still no      │
# │ worker change — that was the point of two settings rather than one.                         │
# └────────────────────────────────────────────────────────────────────────────────────────────┘
COPY apps/stub-cli/ ./apps/stub-cli/
RUN dotnet publish apps/stub-cli/rendlio-stub.csproj -c Release -o /out/stub-cli \
    -p:ContinuousIntegrationBuild=true \
    -p:RestoreLockedMode=true \
    -p:PublishDocumentationFiles=false

# The worker host. Published after the CLI so the swap-day edit above cannot invalidate this
# layer's cache, and so the two publish outputs stay in separate directories: only /opt/rendlio is
# on PATH, and only /opt/rendlio is what swap day replaces.
COPY apps/.editorconfig ./apps/.editorconfig
# The FS-16 §9 metric contract, a ProjectReference out of the worker's .csproj into a sibling lane
# directory. It is copied first because it changes less often than the worker, and it has to be
# copied at all: a COPY set that names only the published project's own directory stops the build
# at CS0234/CS0246 the moment that project references anything outside it. Restore is no help — it
# prints `Skipping project "…" because it was not found.` and then SUCCEEDS, locked mode included,
# because it validates package ids and not project ones. MSBuild reports the dangling reference as
# `warning MSB9008`, drops it, and the compiler then fails on every type that project provided.
# Measured on the SDK pinned above; WorkerImageTests holds this COPY line to the reference graph.
COPY apps/playground-telemetry/src/ ./apps/playground-telemetry/src/
COPY apps/converter-worker/src/ ./apps/converter-worker/src/
RUN dotnet publish apps/converter-worker/src/Rendlio.Playground.Worker/Rendlio.Playground.Worker.csproj \
    -c Release -o /out/worker \
    -p:ContinuousIntegrationBuild=true \
    -p:RestoreLockedMode=true \
    -p:PublishDocumentationFiles=false

# ┌─ THE PROGRESSIVE STEP (B2-PROG): THE REAL CLI, FOR `mode: "diagnose"` ──────────────────────┐
# │ CONFORMANCE.md §5. `diagnose` needs parsing and reporting only — no layout, no emit — so it │
# │ goes real the moment the engine lands F-PARSE-diagnose, months before `convert` can. The    │
# │ image then carries BOTH binaries and the final stage points one setting at each; the worker │
# │ reads PLAY_CLI_CONVERT / PLAY_CLI_DIAGNOSE and needs no change at all. Swap day (B2-20)     │
# │ deletes the stub publish above, points /opt/rendlio at this output and drops the second     │
# │ path — two config values back to one, which is what §5 promises.                            │
# └────────────────────────────────────────────────────────────────────────────────────────────┘
#
# LAST IN THE STAGE, and in this stage rather than one of its own. Last because the ordering rule
# the worker publish above states applies again one level up: `COPY src/` is the whole engine tree
# and the highest-churn input this file has, so every layer it could invalidate is behind it.
#
# In this stage because a third `FROM` buys nothing here and costs a pin: Dockerfile.conformance
# shares this file's SDK digest and WorkerImageTests compares exactly one shared base tag between
# the two files, so a second SDK stage would be a third digest to refresh in step for a build that
# already has this stage's WORKDIR, its repo-root MSBuild files and its .editorconfig in place.
#
# The engine tree is read-only here — rule 1 forbids editing src/, not building it — and the three
# switches are the ones the comment below explains. Measured: with PublishDocumentationFiles off
# the publish emits no .xml at all.
COPY src/ ./src/
# AND FOUR PATHS OUTSIDE src/, because the engine build reaches for them. Measured, not
# predicted, and measured twice: with `COPY src/` alone this publish stopped at
# `CSC : error CS1566: Error reading resource 'Rendlio.Layout.cf-icons.json' -- 'Could not find a
# part of the path '/src/spec/icons/cf-icons.json''` — src/Rendlio.Layout embeds
# `..\..\spec\icons\cf-icons.json` (FS-04 §5.10 names that file as the normative artefact, so the
# project includes it rather than keeping a copy), and `spec/` is on this Dockerfile's ignore list.
# RE-1154 then gave src/Rendlio.Cli two more of them, and the same build said the same thing again
# — on main, because nothing before a merge builds this file:
# `CSC : error CS1566: Error reading resource 'Rendlio.Cli.regional-profile.v1.schema.json' --
# 'Could not find a part of the path '/src/schemas/regional-profile.v1.schema.json''`. That project
# embeds `../../schemas/regional-profile.v1.schema.json`, FS-10 §2's schema for every profile
# document, and `schemas/` is on that same ignore list.
#
# THE THIRD INCLUDE NEVER SAYS ANYTHING, which is why this comment enumerates rather than counts.
# src/Rendlio.Cli also embeds `../../spec/regional-profiles/*.json` (FS-02 §16.4 makes that
# directory the normative artefact), and a WILDCARD include whose directory is absent from the
# context matches nothing rather than failing: MSBuild is silent, CS1566 never fires, and the
# publish succeeds carrying an EMPTY preset catalogue — `--regional-profile <name>` answers by
# printing the shipped set, and the shipped set would be nothing. Measured in the same way, by
# taking the COPY below back out and asking the built image.
#
# THE FOURTH IS RE-1176's, and it is the one that proved the enumeration above is not a closed set
# (RE-1357). src/Rendlio.Recalc embeds `..\..\spec\recalc-profile-v1.yaml` — FS-11 §6's published
# promise of what the external engine evaluates, embedded rather than read from disk so that the
# published artefact and the enforced one cannot become two files — and src/Rendlio.Engine
# references that project, so the publish above reaches it. A PLAIN include, so this is the loud
# half again and it landed on main exactly as the schema did: `CSC : error CS1566: Error reading
# resource 'Rendlio.Recalc.recalc-profile-v1.yaml' -- 'Could not find file
# '/src/spec/recalc-profile-v1.yaml'.'`, then `ERROR: failed to solve` on the publish. Six
# consecutive landing pushes built no converter-worker at all between 2026-12-02 14:08Z and this
# fix, and apps-ci's static reader of this COPY set was red on every one of them.
#
# THE FIFTH IS RE-1299's, and it landed the way the fourth did — the publish red on main before
# anyone read the log. src/Rendlio.Layout embeds `..\..\spec\drawing\preset-geometries.json` (the
# DrawingML preset-geometry catalogue), a plain include, so the loud half again: `CSC : error
# CS1566: Error reading resource 'Rendlio.Layout.preset-geometries.json' -- 'Could not find a part
# of the path '/src/spec/drawing/preset-geometries.json''` on apps-publish run 35196707326
# (2026-12-04), and every worker image build after it until the COPY line below.
#
# So: five `EmbeddedResource` items reaching out of a project cone, across the sixteen projects
# under `src/` — not the one this comment used to claim, not the three that replaced it, and not
# the four the last correction counted. That
# project count is the WIDTH OF THE SWEEP rather than a property of the enumeration beside it, and
# nothing re-reads it: RE-1255 wrote fifteen when fifteen was right, RE-1233 made it sixteen by
# adding src/Rendlio.Images, and it stayed false through RE-1357's rewrite of the other cardinal in
# this very sentence. Re-count `src/*/*.csproj` rather than trust it — an understated width is a
# project nobody re-sweeps, and an out-of-cone include there is the break this block exists to have
# caught. Each is copied at the granularity its own include needs and no wider: the two globbed
# directories whole, the schema and the profile by name, because `spec/` whole would bring the
# fixture corpus and `schemas/` whole would bring FS-09's compat-report schema, and no build here
# reads either. The ignore file re-includes exactly these four paths, and WorkerImageTests derives
# this COPY set from the .csproj files — a wildcard include by the directory it globs — rather than
# trusting the two to stay in step, which is the same argument the ProjectReference closure above
# makes.
COPY spec/icons/ ./spec/icons/
COPY spec/regional-profiles/ ./spec/regional-profiles/
COPY schemas/regional-profile.v1.schema.json ./schemas/regional-profile.v1.schema.json
COPY spec/recalc-profile-v1.yaml ./spec/recalc-profile-v1.yaml
COPY spec/drawing/preset-geometries.json ./spec/drawing/preset-geometries.json
# The seventh of the kind: src/Rendlio.Layout embeds the heights of the lines Excel prints (RE-1890).
COPY spec/fonts/excel-line-metrics.txt ./spec/fonts/excel-line-metrics.txt
# AND A SIXTH, which is not an `EmbeddedResource` and fails LOUDER than the five above (RE-1182).
# src/Rendlio.Recalc ships `native/rendlio-recalc-shim/THIRD-PARTY-NOTICES.txt` into the publish
# output's `licenses/` — the notice-retention bill for the 133 crates compiled into the recalc shim
# (ADR-019 §What ships where) — as a `None` item with `CopyToOutputDirectory`, and that item is
# deliberately UNCONDITIONAL. A plain (non-wildcard) copy item whose source is absent is not a
# silent no-op like the preset glob above: MSBuild stops the publish with
# `error MSB3030: Could not copy the file "…/native/rendlio-recalc-shim/THIRD-PARTY-NOTICES.txt"
# because it was not found`. Measured by deleting the file and building src/Rendlio.Recalc.
#
# The file alone, not the crate directory: the Rust sources are no business of this image.
COPY native/rendlio-recalc-shim/THIRD-PARTY-NOTICES.txt ./native/rendlio-recalc-shim/
# THE FORMULA LIBRARY, built before this file is (RE-1896). src/Rendlio.Recalc lays down what it finds
# under `artifacts/native/` as `runtimes/<rid>/native/`, which is where the engine looks (FS-11 §5.3),
# and finding nothing is no error there: the image then converts and refuses every formula rule. So
# the library is named here, and `docker build` stops where it is missing:
#
#     pwsh -File tools/recalc-shim/build.ps1 -Rid linux-x64
#
# In the release it is the very file every other download carries. One RID, because the image is
# published for linux/amd64 alone.
COPY artifacts/native/linux-x64/librendlio_recalc_shim.so ./artifacts/native/linux-x64/
RUN dotnet publish src/Rendlio.Cli/Rendlio.Cli.csproj -c Release -o /out/real-cli \
    -p:ContinuousIntegrationBuild=true \
    -p:RestoreLockedMode=true \
    -p:PublishDocumentationFiles=false \
    ${RENDLIO_VERSION:+-p:Version=$RENDLIO_VERSION} \
 && if [ ! -f /out/real-cli/rendlio ]; then \
      if [ ! -f /out/real-cli/Rendlio.Cli ]; then \
        echo "the engine CLI publish produced neither 'rendlio' nor 'Rendlio.Cli'" >&2; exit 1; \
      fi; \
      cp /out/real-cli/Rendlio.Cli /out/real-cli/rendlio && chmod +x /out/real-cli/rendlio; \
    fi \
 && find /out/real-cli/runtimes -mindepth 1 -maxdepth 1 ! -name linux-x64 -exec rm -rf {} + \
 && test -s /out/real-cli/runtimes/linux-x64/native/libSkiaSharp.so
# The last two lines keep one platform's native libraries of the fifteen a publish without a runtime
# identifier lays down (ADR-022): the image is linux/amd64, and nothing in it can load the others.

# THE SELECTION, and the only place CLI_SOURCE is read. /out/cli is what the final stage puts at
# /opt/rendlio; both candidates are already published above, so this is a copy and not a build,
# and the value is refused when it is neither word — a misspelt argument that silently built the
# stub would be the failure this argument exists to make impossible.
# `-p:Version` above is the shell's `${VAR:+word}`: the switch is passed only when RENDLIO_VERSION is
# non-empty, so a build with no version argument behaves exactly as before this argument existed.
RUN mkdir -p /out/cli \
 && case "$CLI_SOURCE" in \
      stub) cp -a /out/stub-cli/. /out/cli/ ;; \
      real) cp -a /out/real-cli/. /out/cli/ ;; \
      *) echo "CLI_SOURCE must be 'stub' or 'real', not '$CLI_SOURCE'" >&2; exit 1 ;; \
    esac \
 && test -x /out/cli/rendlio

# THE NAME, AND WHY THIS FILE HAS TO SETTLE IT. FS-10 §1 names the command `rendlio`;
# src/Rendlio.Cli declares no <AssemblyName>, so its publish writes `Rendlio.Cli` — apps/stub-cli
# sets <AssemblyName>rendlio</AssemblyName> explicitly, which is the contrast that makes the gap
# legible. Fixing it belongs in the engine tree this lane may not edit, so the publish above
# normalises the file name instead of teaching the image a second spelling: swap day moves this
# output to /opt/rendlio, where `command -v rendlio` has to answer (apps-publish.yml) and where the
# worker's own default resolves. The apphost embeds the managed assembly's name rather than reading
# its own, so the copy runs the same dll — measured, `rendlio sheets version` answers from it. It is
# conditional so that the day src/Rendlio.Cli sets <AssemblyName> it becomes a no-op and then a
# deletion, and it refuses loudly if neither name is there, because a step that creates the file it
# checks for has stopped being a check.

# All three publishes pass three switches the container cannot infer:
#   ContinuousIntegrationBuild — the root props turn it on only when GITHUB_ACTIONS=true, which is
#     never set inside a build container. Without it the compiler embeds unnormalised paths.
#   RestoreLockedMode         — RENDLIO_LOCKED_RESTORE, which the workflows set and which crosses
#     into a build stage no more than GITHUB_ACTIONS does. The committed packages.lock.json files
#     are a supply-chain control, and an image build that ignored them would be the one build in
#     the repo allowed to resolve something nobody reviewed. The worker's PackageReferences are
#     what that now guards, and the engine CLI's whole reference closure with it — every project
#     under src/ commits a lock file. The count lives in those .csproj files and not here — this
#     comment carried one until a later change lengthened the list without finding it, which is
#     also why the assertion in WorkerImageTests reads the project file. The stub CLI beside them
#     still takes none.
#   PublishDocumentationFiles — GenerateDocumentationFile is on repo-wide for IDE0005's sake, and
#     the resulting .xml is developer documentation with no consumer inside a container.

# --- final stage: ghcr.io/rendlio/converter-worker ---
#
# aspnet, NOT runtime. The worker host takes its generic-host libraries from a FrameworkReference
# on Microsoft.AspNetCore.App rather than a NuGet package (see the .csproj — Lane B may not add
# pins), so on mcr.microsoft.com/dotnet/runtime:10.0 the app fails at startup with a missing
# framework. Nothing here serves HTTP; the shared framework is the host library, not a web server.
# WorkerImageTests holds this file to that, keyed off the FrameworkReference itself.
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4 AS worker

# Links the GHCR package to this repository, which is also what lets the package inherit the
# repository's visibility and permissions instead of needing its own.
LABEL org.opencontainers.image.source="https://github.com/Rendlio/rendlio" \
      org.opencontainers.image.title="rendlio converter-worker" \
      org.opencontainers.image.description="FS-16 playground conversion worker: queue consumer plus the rendlio CLI." \
      org.opencontainers.image.vendor="Dimitrie Vatra"

# Which CLI /opt/rendlio carries, readable off the image config (`docker inspect`) rather than
# inferred from a version line. release.yml asserts `real` on the image it derives the product
# image from; apps-publish.yml states its own value on its build line.
ARG CLI_SOURCE
LABEL io.rendlio.cli-source="${CLI_SOURCE}"

COPY --from=build /out/cli/ /opt/rendlio/
COPY --from=build /out/worker/ /opt/worker/
COPY --from=build /out/real-cli/ /opt/rendlio-real/

# FS-16 §5 step 3 invokes the CLI by name, and WorkerSettings defaults PLAY_CLI_CONVERT and
# PLAY_CLI_DIAGNOSE to `rendlio`. This line is what makes that name resolve, and it is why the
# conformance suite runs against /opt/rendlio/rendlio in apps-publish.yml: same path, same bytes,
# same PATH entry the deployed worker uses.
#
# /opt/rendlio-real is deliberately NOT on PATH. One name must resolve to one binary — the bare
# `rendlio` of FS-16 §5 step 3, the `command -v rendlio` the publish asserts, and the path swap day
# replaces are all that one — so the second binary is reachable only through the absolute path the
# setting below names.
ENV PATH="/opt/rendlio:${PATH}"

# THE WHOLE OF "DIAGNOSE GOES REAL" (CONFORMANCE.md §5): two config values and an image rebuild.
# Both are set explicitly rather than left to their `rendlio` default, because during the transition
# they name different binaries and a default cannot say that. Swap day (B2-20) is the reverse edit:
# /opt/rendlio becomes the real CLI, both values collapse back to one path, and these two lines and
# the second COPY above go together.
#
# Absolute paths, not names: the second binary is off PATH by the paragraph above, and a setting
# that resolved through PATH could only ever reach the first one. `mode: "convert"` — and the step 5
# thumbnail run with it, which is a convert invocation — stays on the stub; only `mode: "diagnose"`
# reaches the engine, which is precisely FS-16 §3.4's privacy path and the reason §5 starts here.
ENV PLAY_CLI_CONVERT=/opt/rendlio/rendlio
ENV PLAY_CLI_DIAGNOSE=/opt/rendlio-real/rendlio

# B2-OPEN-2: FS-16 §5 asks for readOnlyRootFilesystem, which Azure Container Apps exposes no
# securityContext for today. The documented fallback is enforced here instead — a non-root uid,
# baked into the image so it holds whatever the revision forgets to say. uid 10001 owns nothing
# THIS IMAGE INSTALLS: /opt/rendlio and /opt/worker both refuse it. What stays writable is the
# base's three mode-1777 directories (/tmp, /var/tmp, /run/lock) plus the runtime's /dev/shm — not
# this file's doing and not a claim: apps-publish.yml enumerates that set on every publish and
# fails if it changed. The deviation, the measured table and its revisit point (PLAY-12, M5) are
# in README.md under "[B2-OPEN-2]".
#
# A bare uid with no /etc/passwd entry is deliberate: it gives the process no home directory and no
# shell. /tmp is the only path FS-16 §5 step 2 asks to write (PLAY_WORK_ROOT, default /tmp), and
# ACA mounts it as a 512 MiB tmpfs (B2-15) — measured, the host boots unchanged with the root
# filesystem read-only and only that tmpfs writable.
USER 10001

# The framework-dependent .dll rather than the apphost: one entrypoint that is correct on every
# architecture the base image publishes, and it does not depend on UseAppHost, which the SDK turns
# off in some cross-publish configurations.
ENTRYPOINT ["dotnet", "/opt/worker/Rendlio.Playground.Worker.dll"]
