# ghcr.io/rendlio/sheets: the container image of Rendlio Sheets.
#
# release.yml builds it on every version tag, and build.yml on every change. The context is the root of
# the repository, and the formula library has to be built first:
#
#     pwsh -File tools/recalc-shim/build.ps1 -Rid linux-x64
#     docker build -f apps/container/Dockerfile -t ghcr.io/rendlio/sheets:dev .
#     docker run --rm -v "$PWD:/data" ghcr.io/rendlio/sheets:dev sheets convert report.xlsx -o report.pdf
#
# Both base images are pinned by digest, so that the same commit builds on the same base next month. The
# tag beside a digest says what it was pulled as. To move one: `docker pull <tag>`, then the digest that
# `docker image inspect --format '{{index .RepoDigests 0}}' <tag>` answers.

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src

# Both optional. SOURCE_DATE_EPOCH is read by Directory.Build.props: the release date in the banner and
# in every report. Without them the build carries the version and the date of a development build.
ARG RENDLIO_VERSION=
ARG SOURCE_DATE_EPOCH=
ENV SOURCE_DATE_EPOCH=${SOURCE_DATE_EPOCH}

# MSBuild finds these by walking up from a project, so the projects keep their places in the tree.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ ./src/

# The files outside src/ that the engine's projects embed: measurements, icons, shapes, settings. Both
# folders whole, so that a new file needs no line here. The test workbooks stay out (Dockerfile.dockerignore).
COPY spec/ ./spec/
COPY schemas/ ./schemas/
COPY native/rendlio-recalc-shim/THIRD-PARTY-NOTICES.txt ./native/rendlio-recalc-shim/

# The formula library. src/Rendlio.Recalc packs what it finds under artifacts/native/ and finding nothing
# is no error there: the image would convert and refuse every formula rule. Named here, a missing one
# stops the build.
COPY artifacts/native/linux-x64/librendlio_recalc_shim.so ./artifacts/native/linux-x64/

# The three switches stand here because the container does not see the variables that set them on GitHub:
# paths without the build folder, the committed lock files, no developer documentation in the image.
# The command is called `rendlio`, and the project builds `Rendlio.Cli`; the copy runs the same dll.
# The last two lines keep the native libraries of one platform (docs/adr/022): the image is linux/amd64.
RUN dotnet publish src/Rendlio.Cli/Rendlio.Cli.csproj -c Release -o /out/cli \
    -p:ContinuousIntegrationBuild=true \
    -p:RestoreLockedMode=true \
    -p:PublishDocumentationFiles=false \
    ${RENDLIO_VERSION:+-p:Version=$RENDLIO_VERSION} \
 && if [ ! -f /out/cli/rendlio ]; then cp /out/cli/Rendlio.Cli /out/cli/rendlio; fi \
 && test -x /out/cli/rendlio \
 && find /out/cli/runtimes -mindepth 1 -maxdepth 1 ! -name linux-x64 -exec rm -rf {} + \
 && test -s /out/cli/runtimes/linux-x64/native/libSkiaSharp.so

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4 AS sheets

# Without a version and a revision of its own the image would show its base's: 24.04, which is Ubuntu's.
ARG RENDLIO_VERSION
ARG VCS_REF
LABEL org.opencontainers.image.source="https://github.com/Rendlio/rendlio" \
      org.opencontainers.image.title="Rendlio Sheets" \
      org.opencontainers.image.description="Rendlio Sheets: native .xlsx/.xlsm to PDF, PDF/A-2b and PNG on your own machines, with a compatibility report on every run. ENTRYPOINT is the rendlio binary: docker run --rm -v \$PWD:/data ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf" \
      org.opencontainers.image.version="${RENDLIO_VERSION}" \
      org.opencontainers.image.revision="${VCS_REF}" \
      org.opencontainers.image.vendor="Dimitrie Vatra" \
      org.opencontainers.image.licenses="LicenseRef-PurposeSource-1.0"

# The command with the licences of what is in it (licenses/), and the two texts of the product itself,
# which every copy has to carry and no project can publish.
COPY --from=build /out/cli/ /opt/rendlio/
COPY LICENSE.txt NOTICE /opt/rendlio/
ENV PATH="/opt/rendlio:${PATH}"

# Not root: the user owns nothing that this image installs. /data is where the workbooks are mounted.
RUN mkdir -p /data && chmod 1777 /data
WORKDIR /data
USER 10001

ENTRYPOINT ["/opt/rendlio/rendlio"]
