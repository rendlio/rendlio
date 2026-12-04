#!/usr/bin/env bash
# run-inside.sh - the container half of the platform-sensitivity gate.
#
# Runs inside the .NET SDK image with the repo mounted READ-ONLY at /src. `linux-gate.ps1` is what
# starts it; tools/linux-gate/README.md says why the gate is two files rather than one PowerShell
# here-string wrapping a shell script.
#
# Positional arguments, all five always passed:
#   $1  target      the build/test target, repo-relative: a .sln, a .csproj, or a project directory
#   $2  configuration   Debug | Release
#   $3  filter      a --filter expression for `dotnet test`, or "" for the whole target
#   $4  engine      "1" when the target is the engine solution: restore what build.yml restores,
#                   and gate the run with tools/test-gate afterwards. "0" for every other scope.
#   $5  probe       a bash command to run instead of restore/build/test, or "" for the gate
#
# THE ONE HARD CONSTRAINT. CONTRIBUTING.md pins the output tree to bin/<Configuration>/<TFM>/, so a Linux
# build writing into the Windows checkout's own obj/ would leave the next Windows `--no-build` run
# reporting a verdict - green as easily as red - for assemblies it did not build. Nothing here may
# write to /src. The `:ro` mount is what enforces that (the kernel refuses the write, so a mistake
# here fails loudly instead of corrupting the tree); copying to /work is what makes the build
# possible at all, because `dotnet restore` writes packages.lock.json NEXT TO each project file.

set -euo pipefail

target="$1"
configuration="$2"
filter="$3"
engine="$4"
probe="${5:-}"

results='artifacts/linux-gate'

# The mount, before anything reads it. `docker run --volume` hands the HOST half of the spec to the
# daemon, and a host-path form the daemon ACCEPTS is not necessarily a host path the daemon can
# find: an MSYS-style `/c/Users/...` against this box's WSL daemon is accepted and bind-mounts
# nothing, so /src comes up empty and the build below fails on a solution that is not there - a red
# that says nothing about the platform, from a gate that never mounted the tree. RE-567. linux-gate.ps1
# probes the form for that reason and this is the same question asked from the inside, so that a
# hand-rolled `docker run` against this script cannot build an empty tree either.
if [ ! -f /src/global.json ]; then
    printf 'linux-gate: /src does not carry global.json, so this is not the checkout mounted there.\n' >&2
    printf 'linux-gate: the mount is what failed, not the tree - check the --volume host path form.\n' >&2
    exit 1
fi

# The copy. Excluded: build output, because a Windows bin/obj carried in would be picked up as if
# this container had produced it; the uncommitted trees .gitignore already keeps out; and .git,
# which in a git worktree is a FILE pointing at a Windows path that does not exist here. Nothing
# in the suite reads it - repo-root discovery walks up to a marker file, and every repo sweep in
# the suite prunes .git already.
#
# The copy tolerates GNU tar's exit 1 ("file changed as we read it"), and has to: the worktree is
# live while the gate runs - transient working notes are written under .scratch/, and a Windows
# build in another shell writes bin/obj - so the ROOT DIRECTORY's own mtime changes under the read
# even though every one of those paths is excluded here. Measured: the first engine-scope run died
# on exactly that, with nothing wrong with the copy. Exit 2 and up is a real tar failure and still
# fails the run, and so does any failure of the extracting half; beyond that, an unusable copy is
# something the build below reports far more precisely than tar can.
mkdir -p /work
if ! tar -C /src -cf - \
    --warning=no-file-changed \
    --exclude='./.git' \
    --exclude='./.scratch' \
    --exclude='./.idea' \
    --exclude='./.vs' \
    --exclude='./.vscode' \
    --exclude='./artifacts' \
    --exclude='./corpus' \
    --exclude='./findings' \
    --exclude='./fuzz-bin' \
    --exclude='./oracle-output' \
    --exclude='./publish' \
    --exclude='./triage' \
    --exclude='./bin' \
    --exclude='./obj' \
    --exclude='*/bin' \
    --exclude='*/obj' \
    --exclude='*/node_modules' \
    --exclude='*/TestResults' \
    . | tar -C /work -xf -
then
    copy=("${PIPESTATUS[@]}")
    if [ "${copy[0]}" -gt 1 ] || [ "${copy[1]}" -ne 0 ]; then
        printf 'linux-gate: copying /src to /work failed (tar %s | tar %s)\n' "${copy[0]}" "${copy[1]}" >&2
        exit 1
    fi
    printf 'linux-gate: the worktree changed under the copy (tar %s); excluded paths only, continuing\n' "${copy[0]}"
fi
cd /work

# The native lane's one input, and the one scope that gets it. `artifacts/` is excluded from the
# copy above on purpose - it is git-ignored build output and a Windows `bin/`-adjacent tree has no
# business in a Linux build - but `native/native.sln`'s suite P/Invokes the shipped recalc shim and
# FAILS rather than skips without it (CONTRIBUTING.md "Build & test"), and this image carries no Rust
# toolchain to build one. So the library is COPIED for that scope alone, from the read-only mount,
# and every other scope's copy stays as it was: an engine-scope run that suddenly found a
# `runtimes/<rid>/native/` payload would be testing a tree CI does not have
# (`native-shim`'s artefact reaches `build-test` and nothing else).
#
# Absent is not an error here. The lane's own tests report it by name, which is a far better
# message than a copy that failed in a shell script.
if [ "$target" = 'native/native.sln' ] && [ -d /src/artifacts/native ]; then
    mkdir -p /work/artifacts
    cp -r /src/artifacts/native /work/artifacts/
    printf 'linux-gate: staged the recalc shim from artifacts/native/\n'
    ls -l /work/artifacts/native/*/ || true
fi

# shellcheck disable=SC1091
printf 'linux-gate: %s, .NET SDK %s\n' "$(. /etc/os-release && printf '%s' "$PRETTY_NAME")" "$(dotnet --version)"

# The host's trusted roots, when linux-gate.ps1 exported them: appended to the image's own bundle
# rather than replacing it, so the container trusts everything it did plus whatever the host does.
# .NET on Linux builds chains through OpenSSL, which reads SSL_CERT_FILE.
if [ -f /host-roots.pem ]; then
    cat /etc/ssl/certs/ca-certificates.crt /host-roots.pem > /tmp/ca-bundle.pem
    export SSL_CERT_FILE=/tmp/ca-bundle.pem
    export CURL_CA_BUNDLE=/tmp/ca-bundle.pem
    printf 'linux-gate: trusting the host root store as well as the image'"'"'s\n'
fi

if [ -n "$probe" ]; then
    printf 'linux-gate: probe, not the gate: %s\n' "$probe"
    bash -c "$probe"
    exit
fi

printf 'linux-gate: %s, %s\n' "$target" "$configuration"

# NuGetAudit off, and only here. The audit downloads a vulnerability database from the source on
# every restore, so under this box's TLS interception it fails - and TreatWarningsAsErrors is
# repo-wide, which turns that failure (NU1900) into a restore error before a line is compiled.
# Nothing is lost: the audit is a property of the dependency graph, not of the operating system, so
# it says the same thing on the Windows run and in CI, where it has the network it needs. The
# supply-chain gate proper is tools/licence-gate in build.yml.
dotnet restore "$target" -p:NuGetAudit=false

# The engine solution restores what build.yml restores, every line of it, and for build.yml's
# reason: `tools/licence-gate --require-nuspec` cross-checks each package's declared licence against
# the copy in the LOCAL NUGET CACHE, and licence-gate.Tests runs the real repository through it. A
# cache warmed by rendlio.sln alone is missing the lane solutions' graphs, which nothing in
# rendlio.sln pulls - measured here as 21 DEP013s and two red tests in an otherwise green leg. The
# lane solutions are restored, never built or tested: this scope is the engine's.
if [ "$engine" = '1' ]; then
    dotnet restore apps/apps.sln -p:NuGetAudit=false
    dotnet restore apps/licence-service/Rendlio.Commerce.sln -p:NuGetAudit=false
    dotnet restore native/native.sln -p:NuGetAudit=false
fi

# -warnaserror re-asserts the repo-wide TreatWarningsAsErrors, exactly as build.yml and apps-ci.yml
# do: a warning that only the Linux compiler emits is one of the things this leg is here to find.
dotnet build "$target" -c "$configuration" --no-restore -warnaserror

# Every runtime the build just produced output for has to exist here, or `dotnet test` starts a
# host it cannot launch. `tests/Rendlio.Report.Tests` and `tests/Rendlio.Ooxml.Tests` multi-target
# net8.0 - the lower TFM the libraries ship (Directory.Build.props) - and the SDK image carries the
# 10.0 runtime alone, while the GitHub runner image happens to carry 8.0 as well. Measured without
# this: both hosts died with "You must install or update .NET to run this application", both runs
# were ABORTED, and it was tools/test-gate rather than the summary line that said so. Derived from
# the output tree rather than hard-coded, so a third TFM needs no edit here.
for framework in $(
    find . -type d -path "*/bin/$configuration/net*" -not -path "*/bin/$configuration/net*/*" \
        -printf '%f\n' | sort -u
); do
    version="${framework#net}"
    case "$version" in
        '' | *[!0-9.]*) continue ;;
    esac

    if compgen -G "/usr/share/dotnet/shared/Microsoft.NETCore.App/${version%%.*}.*" > /dev/null; then
        continue
    fi

    printf 'linux-gate: %s needs a runtime the image does not carry; installing %s\n' "$framework" "$version"
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
    bash /tmp/dotnet-install.sh --channel "$version" --runtime dotnet --install-dir /usr/share/dotnet --no-path
done

arguments=("$target" -c "$configuration" --no-build --logger trx --results-directory "$results")
if [ -n "$filter" ]; then
    arguments+=(--filter "$filter")
fi

# The tests' exit code is HELD here rather than acted on, and `set -e` at the top of this file is
# what makes that necessary: an unguarded `dotnet test` that fails aborts the script on this line,
# and the test-gate check below never runs - on exactly the run that needed it. CONTRIBUTING.md says the
# opposite in as many words: "Run the second EVEN WHEN THE FIRST EXITS NON-ZERO - that is when it
# has the most to say, because it names the assembly that aborted or went missing." `build.yml`
# has always honoured that (`continue-on-error` on its Test step, `if: always()` on its gate step);
# the container leg was the one place the rule was written down and then sequenced away. RE-1104.
#
# Measured before the fix: two engine-scope runs in one turn hit the VSTest host stop
# (`PortableSymbolReader.Dispose()`, tools/test-gate/README.md §"Why a host stops"), both ended
# `linux-gate: FAIL (1)` under the divergence banner with all 30 assemblies reporting
# `Passed!  - Failed: 0`, and neither log carried a test-gate line anywhere. TRN003 - "re-run once,
# whole" - and a real Linux-only red are then the same two lines on the console, which is the one
# judgement this whole gate exists to let a contributor make.
tests=0
dotnet test "${arguments[@]}" || tests=$?

# Only the engine solution gets this - spec/test-assemblies.json declares the engine's assemblies,
# so any other scope is TRN007 ("results for an assembly the manifest does not declare") by
# construction. A red gate fails the run in its own right; a green one does not rescue a red
# `dotnet test`, which is what the final `exit` is for. A run with no TRX at all reaches the gate
# too and is told so by name - no results directory means every declared assembly is missing.
if [ "$engine" = '1' ]; then
    dotnet run --project tools/test-gate -- check --results "$results" || exit $?
fi

exit "$tests"
