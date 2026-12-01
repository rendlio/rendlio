# playground-cleanup — the FS-16 §6 retention enforcer, as an ACA Job image.
#
# Build context is the REPOSITORY ROOT, not this directory: central package management puts the
# pins in the root Directory.Packages.props and the SDK version in the root global.json, so a
# restore that cannot see them resolves nothing.
#
#     docker build -f apps/playground-api/jobs/playground-cleanup/Dockerfile \
#         -t ghcr.io/rendlio/playground-cleanup:dev .
#
# Dockerfile.dockerignore beside this file is what keeps that context small — BuildKit prefers
# `<dockerfile>.dockerignore` over the context root's, which is how a lane keeps its ignore rules
# inside its own tree.
#
# The runtime image, not aspnet: this job has no ingress, no Kestrel and no HTTP surface. It opens
# two containers, deletes what is expired and exits.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT=apps/playground-api/jobs/playground-cleanup/src/Rendlio.Playground.Cleanup
WORKDIR /src

# The three root files first, so a change to the job's own sources does not invalidate the restore
# layer. global.json pins the SDK (rollForward latestFeature), Directory.Packages.props holds every
# version, Directory.Build.props holds warnings-as-errors and the lock-file settings.
COPY global.json Directory.Build.props Directory.Packages.props ./

COPY ${PROJECT}/ ${PROJECT}/

# --locked-mode, deliberately: RestoreLockedMode is on only under RENDLIO_LOCKED_RESTORE, which the
# workflows set and a build stage never sees, so without this an image build would be the one place
# in the repo where a drifted graph resolved silently. The committed packages.lock.json is
# copied above and is what this asserts against.
RUN dotnet restore ${PROJECT}/Rendlio.Playground.Cleanup.csproj --locked-mode

# -warnaserror re-asserts the repo-wide setting, so a local override could never slip through into
# a published image.
RUN dotnet publish ${PROJECT}/Rendlio.Playground.Cleanup.csproj \
        -c Release \
        -o /app \
        --no-restore \
        -warnaserror

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# A numeric uid rather than a named user: the runtime image defines none above root, and Container
# Apps only needs the process not to be root. Nothing here writes to the filesystem — the job reads
# environment variables, talks to Blob Storage and writes counts to stdout — so /app stays owned by
# root and readable by everyone, which is the smaller surface.
USER 10001

ENTRYPOINT ["dotnet", "Rendlio.Playground.Cleanup.dll"]
