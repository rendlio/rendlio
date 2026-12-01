# apps/playground-api/Dockerfile — ghcr.io/rendlio/playground-api
#
# The FS-16 §3 HTTP surface as a Container Apps app: the minimal API in
# src/Rendlio.Playground.Api, published framework-dependent onto the ASP.NET Core runtime image.
# Internal images are named after the app (FS-16 §1, FS-00 §2); the product image is
# `ghcr.io/rendlio/sheets` and is not built here. GHCR is the registry of record — never Docker Hub.
#
# BUILD CONTEXT IS THE REPOSITORY ROOT, not this directory:
#
#     docker build -f apps/playground-api/Dockerfile -t ghcr.io/rendlio/playground-api:dev .
#
# Central package management is repo-wide (apps/README.md, "Dependencies"), so a restore that could
# not see global.json, Directory.Build.props and Directory.Packages.props would either fail or
# resolve a graph nobody reviewed — and this project's ProjectReference reaches into a SIBLING lane
# directory, apps/playground-telemetry, which a context rooted here could not see at all. A
# Dockerfile whose context was this directory would have to reach outside it, which Docker does not
# allow.
#
# Dockerfile.dockerignore beside this file is what keeps that context small — BuildKit prefers
# `<dockerfile>.dockerignore` over the context root's, which is how a lane keeps its ignore rules
# inside its own tree.
#
# BASE IMAGES ARE PINNED BY DIGEST, and the tag beside each digest is what it was pulled by, kept
# so a human can see which channel is being tracked. They are the same two digests
# apps/converter-worker/Dockerfile pins, deliberately: one repository, one pair of bases to refresh.
# A floating tag would make "rebuilds reproducibly" untrue on someone else's Tuesday — the same
# commit would produce a different image the day Microsoft republishes 10.0.

# --- build stage ---
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:e1ffd2a92ae84c1291bc1b6887501f8af98e6331e7af6d4c8d37168c5e87a64c AS build
WORKDIR /src

# The repo-wide MSBuild configuration first, then the project files and their lock files, then
# restore — so a source-only change reuses the restore layer. .editorconfig is copied because
# EnforceCodeStyleInBuild is on repo-wide: without it the code-style analyzers would run at
# different severities inside the image than in CI, and a build that is green here could be red
# there. apps/.editorconfig is the lane's own section on top of it.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY apps/.editorconfig apps/

# The referenced project before the referencing one: a COPY set that named only the published
# project's own directory would stop the build at CS0234/CS0246, because restore validates package
# ids and not project ones — it prints `Skipping project "…" because it was not found.` and then
# SUCCEEDS, locked mode included. Measured here the same way apps/converter-worker measured it:
# without this pair the publish below fails on every type Rendlio.Playground.Telemetry provides.
COPY apps/playground-telemetry/src/Rendlio.Playground.Telemetry/Rendlio.Playground.Telemetry.csproj \
     apps/playground-telemetry/src/Rendlio.Playground.Telemetry/packages.lock.json \
     apps/playground-telemetry/src/Rendlio.Playground.Telemetry/
COPY apps/playground-api/src/Rendlio.Playground.Api/Rendlio.Playground.Api.csproj \
     apps/playground-api/src/Rendlio.Playground.Api/packages.lock.json \
     apps/playground-api/src/Rendlio.Playground.Api/

# --locked-mode, not a plain restore: RestoreLockedMode is on only under RENDLIO_LOCKED_RESTORE,
# which the workflows set and which is never set inside a build stage, so without this an image
# build would be the one place in the repo where a drifted graph resolved silently. The committed
# packages.lock.json files are copied above and are what this asserts against — both of them,
# because the restore walks the reference.
RUN dotnet restore apps/playground-api/src/Rendlio.Playground.Api --locked-mode

COPY apps/playground-telemetry/src/Rendlio.Playground.Telemetry/ apps/playground-telemetry/src/Rendlio.Playground.Telemetry/
COPY apps/playground-api/src/Rendlio.Playground.Api/ apps/playground-api/src/Rendlio.Playground.Api/

# Three switches the container cannot infer, and one it re-asserts:
#   ContinuousIntegrationBuild — the root props turn it on only when GITHUB_ACTIONS=true, which is
#     never set inside a build container. Without it the compiler embeds unnormalised paths and the
#     same commit stops producing the same assembly — the FS-00 §3 R4 determinism rule applied to
#     the container.
#   PublishDocumentationFiles — GenerateDocumentationFile is on repo-wide for IDE0005's sake, and
#     the resulting .xml is developer documentation with no consumer inside a container.
#   -warnaserror re-asserts the repo-wide setting, so a local override could never slip through
#     into a published image.
# Never pass -p:Platform=… here or anywhere: the root Directory.Build.props pins AnyCPU and an
# override splits the output tree in two.
RUN dotnet publish apps/playground-api/src/Rendlio.Playground.Api \
        --configuration Release \
        --no-restore \
        -warnaserror \
        -p:ContinuousIntegrationBuild=true \
        -p:PublishDocumentationFiles=false \
        --output /app

# --- final stage: ghcr.io/rendlio/playground-api ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:a4556ed033fa96f984bb7a8d348851cb2d36b1281dd2420070045f664fbb5f94 AS final

# Links the GHCR package to this repository, which is also what lets the package inherit the
# repository's visibility and permissions instead of needing its own.
LABEL org.opencontainers.image.source="https://github.com/Rendlio/rendlio" \
      org.opencontainers.image.title="rendlio playground-api" \
      org.opencontainers.image.description="FS-16 playground HTTP surface: upload, job status, artefact links. Listens on 8080; GET /health is the container probe." \
      org.opencontainers.image.vendor="Dimitrie Vatra"

# A non-root user at a fixed uid, created the same way the base image creates its own `app` user.
# The uid is 10001 rather than the base image's because the Container Apps resource names it
# explicitly: a `runAsUser` and an image that disagree is a container that cannot read its own files.
RUN groupadd --gid 10001 rendlio \
 && useradd --uid 10001 --gid 10001 --create-home --shell /usr/sbin/nologin rendlio

WORKDIR /app
COPY --from=build --chown=10001:10001 /app .

# No diagnostic IPC socket. It is the one thing a .NET process creates under /tmp without being
# asked, and FS-16's container hardening gives this app a read-only root filesystem — so leaving it
# on would mean either a writable mount this app has no other use for, or a warning on every start.
ENV DOTNET_EnableDiagnostics=0

# 8080 is PlaygroundApiHost.DefaultUrls and the Bicep seed's `targetPort`, and the app binds it with
# no configuration at all — an explicit ASPNETCORE_URLS on the revision still wins. Declared here so
# `docker inspect` says which port the probe and the ingress are meant to reach; EXPOSE publishes
# nothing by itself.
EXPOSE 8080

# The app reads its whole configuration from the environment — the PLAY_* namespace — and none of it
# is set here. Nothing in this image is required for it to start: with no storage account configured
# the FS-16 §3.1/§3.4 ladders answer 501 and GET /health still answers 200, which is what the publish
# workflow's smoke asserts. A default in an image is a default in a registry.

USER 10001:10001

# `dotnet <dll>` rather than the apphost, so the entry point does not depend on the apphost's
# executable bit surviving a COPY.
ENTRYPOINT ["dotnet", "Rendlio.Playground.Api.dll"]
