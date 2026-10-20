# apps/converter-worker/Dockerfile — ghcr.io/rendlio/converter-worker
#
# The playground's conversion worker: the FS-16 §4/§5 host plus the `rendlio` CLI it runs as a
# child process. Internal images are named after the app (FS-00 §2); the product image stays
# `rendlio/rendlio` and is not built here. GHCR is the registry of record — never Docker Hub.
#
# NO LICENCE FILE IS PRESENT IN THIS IMAGE OR ITS ENVIRONMENT, BY DESIGN: the engine reads none.
# Nothing below copies a
# `Rendlio.license`, and nothing sets `RENDLIO_LICENSE` — apps-publish.yml greps the built
# filesystem *and* every layer for both spellings and fails the publish if either appears. The
# worker also scrubs both out of the child's environment at run time (Cli/CliRunner.cs), so a
# licence would have to be mis-set in two places at once to reach the engine.
#
# BUILD CONTEXT IS THE REPO ROOT, not this directory:
#
#     docker build -f apps/converter-worker/Dockerfile -t ghcr.io/rendlio/converter-worker:dev .
#
# The full recipe, the digest-refresh procedure and the readOnlyRootFilesystem deviation
# (B2-OPEN-2) are in README.md, "The image".
#
# BASE IMAGES ARE PINNED BY DIGEST, and the tag beside each digest is what it was pulled by, kept
# so a human can see which channel is being tracked. A floating tag would make "rebuilds
# reproducibly" untrue on someone else's Tuesday: the same commit would produce a different image
# the day Microsoft republishes 10.0.

# --- build stage ---
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:e1ffd2a92ae84c1291bc1b6887501f8af98e6331e7af6d4c8d37168c5e87a64c AS build
WORKDIR /src

# The repo-root MSBuild files come first and the projects keep their repo-relative paths, which is
# the one deliberate departure from the bootstrap README §2 sketch (it publishes from a flat
# `/s/stub-cli/`). Those files are what make the build reproducible at all — Deterministic, the
# AnyCPU output pin, central package management, RestorePackagesWithLockFile — and MSBuild only
# finds them by walking UP from the project, so a flattened copy silently builds under SDK
# defaults instead. `.editorconfig` travels with them for the same reason: EnforceCodeStyleInBuild
# is on repo-wide and the IDE severities live there.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./

# ┌─ SWAP DAY (B2-20) IS THIS STAGE AND NOTHING ELSE ──────────────────────────────────────────┐
# │ Point the two lines below at the real CLI's project instead of `apps/stub-cli` and delete   │
# │ the stub. The final stage, the worker host, `/opt/rendlio`, PATH and the uid do not change, │
# │ because the CLI lands at the path the real binary will occupy and the worker's invocation   │
# │ line (FS-16 §5 step 3) resolves `rendlio` from PATH either way — byte-identical against      │
# │ stub and real CLI. The progressive step (B2-PROG) is smaller still: add a SECOND binary     │
# │ here and point PLAY_CLI_DIAGNOSE at it, with no worker change at all.                       │
# └────────────────────────────────────────────────────────────────────────────────────────────┘
COPY apps/stub-cli/ ./apps/stub-cli/
RUN dotnet publish apps/stub-cli/rendlio-stub.csproj -c Release -o /out/cli \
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

# Both publishes pass three switches the container cannot infer:
#   ContinuousIntegrationBuild — the root props turn it on only when GITHUB_ACTIONS=true, which is
#     never set inside a build container. Without it the compiler embeds unnormalised paths.
#   RestoreLockedMode         — same condition, same reason. The committed packages.lock.json files
#     are a supply-chain control, and an image build that ignored them would be the one build in
#     the repo allowed to resolve something nobody reviewed. The worker's PackageReferences are
#     what that now guards. The count lives in that .csproj and not here — this comment carried
#     one until a later work item lengthened the list without finding it, which is also why the
#     assertion in WorkerImageTests reads the project file. The stub CLI beside it still takes none.
#   PublishDocumentationFiles — GenerateDocumentationFile is on repo-wide for IDE0005's sake, and
#     the resulting .xml is developer documentation with no consumer inside a container. Dropping
#     it also keeps the licence grep literal: CliRunner's doc comments *name* RENDLIO_LICENSE while
#     explaining why the worker strips it, and shipping that XML would make the publish gate fail
#     on a comment about not doing the thing.

# --- final stage: ghcr.io/rendlio/converter-worker ---
#
# aspnet, NOT runtime. The worker host takes its generic-host libraries from a FrameworkReference
# on Microsoft.AspNetCore.App rather than a NuGet package (see the .csproj — Lane B may not add
# pins), so on mcr.microsoft.com/dotnet/runtime:10.0 the app fails at startup with a missing
# framework. Nothing here serves HTTP; the shared framework is the host library, not a web server.
# WorkerImageTests holds this file to that, keyed off the FrameworkReference itself.
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:a4556ed033fa96f984bb7a8d348851cb2d36b1281dd2420070045f664fbb5f94 AS worker

# Links the GHCR package to this repository, which is also what lets the package inherit the
# repository's visibility and permissions instead of needing its own.
LABEL org.opencontainers.image.source="https://github.com/Rendlio/rendlio" \
      org.opencontainers.image.title="rendlio converter-worker" \
      org.opencontainers.image.description="FS-16 playground conversion worker: queue consumer plus the rendlio CLI." \
      org.opencontainers.image.vendor="Dimitrie Vatra"

COPY --from=build /out/cli/ /opt/rendlio/
COPY --from=build /out/worker/ /opt/worker/

# FS-16 §5 step 3 invokes the CLI by name, and WorkerSettings defaults PLAY_CLI_CONVERT and
# PLAY_CLI_DIAGNOSE to `rendlio`. This line is what makes that name resolve, and it is why the
# conformance suite runs against /opt/rendlio/rendlio in apps-publish.yml: same path, same bytes,
# same PATH entry the deployed worker uses.
ENV PATH="/opt/rendlio:${PATH}"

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
