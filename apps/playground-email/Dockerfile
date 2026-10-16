# apps/playground-email/Dockerfile — the FS-16 §1 `playground-email` ACA Job image.
#
# BUILD CONTEXT IS THE REPOSITORY ROOT, not this directory:
#
#   docker build -f apps/playground-email/Dockerfile -t playground-email .
#
# Central package management is repo-wide (apps/README.md, "Dependencies"), so a restore that could
# not see global.json, Directory.Build.props and Directory.Packages.props would either fail or
# resolve a graph nobody reviewed. A Dockerfile whose context was this directory would have to
# reach outside it, which Docker does not allow.
#
# THE RUNTIME BASE IS THE ASP.NET IMAGE, NOT THE RUNTIME IMAGE, and that is not a copy-paste
# mistake. The job takes zero NuGet packages, so Microsoft.Extensions.Hosting arrives as a
# FrameworkReference on Microsoft.AspNetCore.App — see the project file for why. On
# mcr.microsoft.com/dotnet/runtime:10.0 that framework is absent and the process fails at startup.
# Nothing here serves HTTP; the shared framework is the host library, not a web server.

# The SDK and runtime tags are arguments so the ops repo can pin a digest without editing this file.
# They deliberately default to the same major the repo's global.json pins.
ARG SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0
ARG RUNTIME_IMAGE=mcr.microsoft.com/dotnet/aspnet:10.0

FROM ${SDK_IMAGE} AS build
WORKDIR /src

# The repo-wide MSBuild configuration first, then the project file and its lock file, then restore —
# so a source-only change reuses the restore layer. .editorconfig is copied because
# EnforceCodeStyleInBuild is on repo-wide: without it the code-style analyzers would run at
# different severities inside the image than in CI, and a build that is green here could be red
# there.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY apps/.editorconfig apps/
COPY apps/playground-email/src/Rendlio.Playground.Email/Rendlio.Playground.Email.csproj \
     apps/playground-email/src/Rendlio.Playground.Email/packages.lock.json \
     apps/playground-email/src/Rendlio.Playground.Email/

# --locked-mode, not a plain restore: the lock file is committed (Directory.Build.props), and an
# image that quietly resolved something else would ship a graph no gate had seen.
RUN dotnet restore apps/playground-email/src/Rendlio.Playground.Email --locked-mode

COPY apps/playground-email/src/Rendlio.Playground.Email/ apps/playground-email/src/Rendlio.Playground.Email/

# ContinuousIntegrationBuild normalises embedded paths, so the same commit produces the same
# assembly whoever builds the image — the FS-00 §3 R4 determinism rule applied to the container.
# Never pass -p:Platform=… here or anywhere: the root Directory.Build.props pins AnyCPU and an
# override splits the output tree in two.
RUN dotnet publish apps/playground-email/src/Rendlio.Playground.Email \
        --configuration Release \
        --no-restore \
        -p:ContinuousIntegrationBuild=true \
        --output /app

FROM ${RUNTIME_IMAGE} AS final

# A non-root user at a fixed uid, created the same way the base image creates its own `app` user.
# The uid is 10001 rather than the base image's because the ACA Job resource names it explicitly: a
# `runAsUser` and an image that disagree is a container that cannot read its own files.
RUN groupadd --gid 10001 rendlio \
 && useradd --uid 10001 --gid 10001 --create-home --shell /usr/sbin/nologin rendlio

WORKDIR /app
COPY --from=build --chown=10001:10001 /app .

# No diagnostic IPC socket. It is the one thing a .NET process creates under /tmp without being
# asked, and FS-16's container hardening gives this job a read-only root filesystem — so leaving it
# on would mean either a writable mount this job has no other use for, or a warning on every start.
ENV DOTNET_EnableDiagnostics=0

# The job reads its whole configuration from the environment — PLAY_EMAILS_QUEUE, PLAY_EMAIL_FROM,
# PLAY_EMAIL_POISON_DEQUEUES — and POSTMARK_SERVER_TOKEN as a Key Vault REFERENCE resolved by the
# job's managed identity. None of them is set here, and the token never may be: a default in an
# image is a default in a registry.

USER 10001:10001

# `dotnet <dll>` rather than the apphost, so the entry point does not depend on the apphost's
# executable bit surviving a COPY.
ENTRYPOINT ["dotnet", "Rendlio.Playground.Email.dll"]
