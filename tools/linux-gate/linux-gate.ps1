#Requires -Version 7
<#
.SYNOPSIS
    The platform-sensitivity gate — builds and tests a chosen scope on Linux, in a container, from
    this Windows checkout.

.DESCRIPTION
    Every workflow in `.github/workflows/` runs on `ubuntu-latest`, and every local gate
    (implement, review, test, verify) runs locally on Windows. Merges are local fast-forward
    pushes, so CI's Linux verdict arrives only AFTER `main` has moved: a change that is green on
    Windows and red on Ubuntu is invisible to every pre-merge gate this project has.

    That is not hypothetical. `Uri.TryCreate("/a/t.png", UriKind.Absolute)` returns true on Unix —
    a rooted POSIX path parses as an implicit `file:` URI — and false on Windows, so a refusal
    branch in the playground's sample gallery selected differently per OS. It passed every
    Windows-side gate and reddened `apps-ci`; three consecutive pushes to `main` rode the red
    before b156759c fixed it. The mirror class inverts the OS and CI cannot see it at all:
    `File.Move(overwrite: true)` throws `UnauthorizedAccessException` on Windows only (RE-88).

    This script runs the build and the tests on Ubuntu before the merge. It is the ACTION half of
    the gate; `docs/DEVELOPMENT.md` §6 ("Platform-sensitivity gate") is the TRIGGER half — the
    checklist of APIs whose behaviour differs by OS, and the rule for when a diff has to come
    through here.

    What it does NOT do, so nothing reads a pass as wider than it is: no `dotnet format` (both CI
    workflows already run it on Linux), no locked-mode restore (`RestoreLockedMode` is on under
    `RENDLIO_LOCKED_RESTORE` only, which every workflow sets and this leg does not, because it does
    not pretend to be CI), and no Azurite — a scope whose
    tests need the storage emulator skips or fails those here exactly as it would on a bare
    developer machine.

.PARAMETER Scope
    `engine`, `apps` or `licence` for the three solutions CI builds, `native` for the fourth lane
    (`native/native.sln`, whose suite P/Invokes the recalc shim and needs
    `tools/recalc-shim/build.ps1 -Rid linux-x64` run first), or any repo-relative path to a `.sln`,
    a `.csproj` or a project directory — a single test project is a valid scope.

.PARAMETER Configuration
    `Release` (the default, and what both CI workflows use) or `Debug`.

.PARAMETER Filter
    A `dotnet test --filter` expression. Narrows the run while chasing one divergence; a verdict
    for the work item is a run with no filter.

.PARAMETER Probe
    A bash command to run inside the container instead of the gate, with the repo copy as the
    working directory. This is how a suspected divergence gets MEASURED on Linux rather than
    reasoned about — CONTRIBUTING.md's first hard rule, applied to the platform instead of to Excel.

.PARAMETER Image
    The SDK image. The default matches `global.json` (10.0.100, rollForward latestFeature) and the
    `actions/setup-dotnet` step both workflows run.

.NOTES
    Not a member of `rendlio.sln`, for the reason `tools/oracle-probe/README.md` §1 gives about its
    own scripts: there is nothing of Rendlio's in the loop. It drives `docker` and `dotnet`, and a
    C# port of it would have to shell out to exactly the same two commands.

    Nothing here writes into the checkout. The repo is mounted `:ro` and the container copies the
    tree to `/work` before restoring — see `run-inside.sh` for why both halves of that are needed.
    RENDLIO001/002 (no network, no clock) govern `src/`; a tool that pulls a container image and
    restores from nuget.org is outside them.

.EXAMPLE
    pwsh -File tools/linux-gate/linux-gate.ps1 apps

.EXAMPLE
    pwsh -File tools/linux-gate/linux-gate.ps1 apps -Filter 'FullyQualifiedName~SampleGalleryTests'

.EXAMPLE
    # Measured, not assumed: prints True here, False on Windows. That difference is b156759c.
    pwsh -File tools/linux-gate/linux-gate.ps1 -Probe 'echo Console.WriteLine\(Uri.TryCreate\(\"/a/t.png\",UriKind.Absolute,out _\)\)\; > /tmp/u.cs && dotnet run /tmp/u.cs'
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string] $Scope = 'apps',

    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [string] $Filter = '',

    [string] $Probe = '',

    [string] $Image = 'mcr.microsoft.com/dotnet/sdk:10.0'
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path

# The solutions CI builds: build.yml's, the two apps-ci.yml jobs', and the native shim's own test
# lane. Anything else is read as a path, so `apps/playground-api/tests/Rendlio.Playground.Api.Tests`
# is a scope too.
#
# `native` is LIVE since RE-1153 phase 2a-ii created `native/native.sln` — the suite that P/Invokes
# the shipped recalc shim, outside `rendlio.sln` because it FAILS rather than skips without a
# library a container Rust build produces (CONTRIBUTING.md "Build & test"). Its counterpart landed in the
# same commit: the `GateScopes` row in `tests/Rendlio.Cli.Tests/PlatformSensitivityGateTests.cs`,
# which ASSERTS every scope it names resolves to an existing file, so the two halves are pinned in
# both directions rather than only here.
#
# The `native` leg needs the linux-x64 library, and the container has no Rust toolchain: build it
# first with `pwsh -File tools/recalc-shim/build.ps1 -Rid linux-x64` and `run-inside.sh` stages
# `artifacts/native/` into the copy for this scope alone.
$Targets = @{
    engine  = 'rendlio.sln'
    apps    = 'apps/apps.sln'
    licence = 'apps/licence-service/Rendlio.Commerce.sln'
    native  = 'native/native.sln'
}

# The package cache is a named docker volume, never a bind mount of the host's: a Linux container
# writing into the cache every other run on this box restores from is a shared-state risk taken
# for a speed gain, and a bind-mounted Windows directory is the slowest filesystem available to the
# container anyway. The volume survives between runs, so only a cold one pays for the download.
#
# It is also deliberately a real cache and not a NuGet *fallback folder* over the host's, which is
# what this script did first. A fallback folder resolves without copying, so packages never land in
# the global packages folder — and `tools/licence-gate --require-nuspec` reads its licences from
# exactly that folder. Measured: the engine leg came back with two licence-gate failures and eleven
# DEP013s for packages sitting extracted on the host all along. The gate must not manufacture
# failures, so the cache the container restores into is the cache the tools then read.
$NugetVolume = 'rendlio-linux-gate-nuget'

# Which means the container has to be able to REACH nuget.org, and on a box whose TLS is
# intercepted it cannot: measured here, it is handed a nuget.org certificate reissued by a local
# scanning proxy whose root only the Windows store carries, and restore dies with NU1301. Exporting
# the machine's trusted roots makes the container's view of the network the host's view — the same
# interception, verified the same way, and no authority the host was not already trusting. The
# bundle goes to TEMP, never into the repo, and is rewritten every run.
$RootBundle = Join-Path ([System.IO.Path]::GetTempPath()) 'rendlio-linux-gate-host-roots.pem'
try {
    $pem = [System.Text.StringBuilder]::new()
    foreach ($certificate in Get-ChildItem 'Cert:\LocalMachine\Root') {
        [void]$pem.AppendLine('-----BEGIN CERTIFICATE-----')
        [void]$pem.AppendLine([Convert]::ToBase64String($certificate.RawData, 'InsertLineBreaks'))
        [void]$pem.AppendLine('-----END CERTIFICATE-----')
    }

    [System.IO.File]::WriteAllText($RootBundle, $pem.ToString().Replace("`r`n", "`n"))
}
catch {
    Write-Host "linux-gate: could not export the host's trusted roots ($_) — the container keeps its own."
    $RootBundle = $null
}

$Target = if ($Targets.ContainsKey($Scope)) { $Targets[$Scope] } else { $Scope.Replace('\', '/') }

if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot $Target))) {
    throw "scope '$Scope' resolved to '$Target', which does not exist under $RepoRoot. " +
        "Pass one of: $($Targets.Keys -join ', '), or a repo-relative path to a .sln, .csproj or project directory."
}

try {
    $serverOs = ((& docker version --format '{{.Server.Os}}' 2>&1) -join ' ').Trim()
}
catch {
    # `docker` not on PATH at all: without this the run dies on a CommandNotFoundException, which
    # reads as a broken script rather than as a missing prerequisite.
    $serverOs = "$_"
    $global:LASTEXITCODE = 1
}

if ($LASTEXITCODE -ne 0) {
    throw "docker is not answering ($serverOs). The gate needs a running Linux-container daemon; " +
        'on this box that is Rancher Desktop with the WSL2 backend.'
}

if ($serverOs -ne 'linux') {
    throw "the docker daemon is serving '$serverOs' containers, not 'linux'. Switch it to Linux " +
        'containers — a Windows-container run would re-measure the platform this checkout is already on.'
}

# The host-path form the DAEMON takes. `docker run --volume` hands the host half of the spec to the
# daemon, and the daemon on this box is Rancher Desktop's WSL distribution — a Linux daemon reached
# over `npipe:////./pipe/docker_engine` which performs no Windows-path translation, so a
# drive-letter path is not a path it has and it refuses the spec before the container starts. Docker
# Desktop translates and Rancher does not, which is why the form is decided per run rather than
# written down here: RE-567 was every scope of this gate at exit 125 on this box, the volume spec
# being built once, above, before the scope is ever used.
#
# Measured, one `docker run --volume <form>:/probe:ro … ls /probe/global.json` per form:
#
#   C:\Users\…       exit 125, `invalid volume specification`
#   C:/Users/…       exit 125, `invalid volume specification`  — what this script used to pass
#   /c/Users/…       spec ACCEPTED, mount EMPTY: `ls: cannot access '/probe/global.json'`
#   /mnt/c/Users/…   exit 0, `global.json` readable
#
# The third row is why the form is probed rather than read off `docker info`'s `OperatingSystem`
# string, and why the MSYS form is not one of the candidates below. A wrong guess there does not
# fail: it mounts nothing, and a gate whose /src is empty reports a red that says nothing about the
# platform — or, for a scope narrow enough to have nothing to build, a pass. So what the probe
# asserts is the CONTENT of each mount, never that docker accepted its spec.
function ConvertTo-MountPath {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [ValidateSet('drive-letter', 'wsl-automount')] [string] $Form
    )

    $slashed = $Path.Replace('\', '/')

    # `/mnt/<drive>/<rest>`, WSL2's default automount root. Not `wslpath -a`, which is the same
    # answer by way of a subprocess with an output encoding and a default distribution to get wrong;
    # and because the form is probed rather than trusted, a box under a non-default `automount.root`
    # fails loudly below instead of silently mounting the wrong thing.
    if ($Form -eq 'wsl-automount' -and $slashed -match '^([A-Za-z]):/(.*)$') {
        return "/mnt/$($Matches[1].ToLowerInvariant())/$($Matches[2])"
    }

    return $slashed
}

# Both host paths go through the one translation, and the probe checks both. The bundle matters as
# much as the checkout: without `/host-roots.pem` the container's restore dies `NU1900` against
# nuget.org on this TLS-intercepted box (§4 of the README), which reads as a dependency problem and
# is a trust-store one. A file bind mount whose host side the daemon cannot find comes up as a
# DIRECTORY, and `run-inside.sh`'s `[ -f /host-roots.pem ]` then skips it in silence — so `-f`, a
# regular file, is what the probe asks for, of the bundle and of the marker alike.
$MountForm = $null
$rejected = @()

foreach ($form in @('drive-letter', 'wsl-automount')) {
    # Not `$probe`: PowerShell variable names are case-insensitive, so that is the -Probe PARAMETER,
    # and being declared `[string]` it would take an assigned array by coercing it to one
    # space-joined argument — a docker invocation of `docker 'run --rm --volume …'`, and the
    # caller's probe command silently gone.
    $mountProbe = @(
        'run', '--rm',
        '--volume', ((ConvertTo-MountPath -Path $RepoRoot -Form $form) + ':/probe:ro')
    )
    $expected = @('/probe/global.json')

    if ($RootBundle) {
        $mountProbe += @('--volume', ((ConvertTo-MountPath -Path $RootBundle -Form $form) + ':/probe-roots.pem:ro'))
        $expected += '/probe-roots.pem'
    }

    # What the container is asked is deliberately not `test -f A && test -f B`, whose only output on
    # failure is an exit code. THREE different things fail this probe, and an exit code tells them
    # apart only by accident: the image could not be pulled, the daemon refused the spec, or the
    # spec was accepted and the mount came up empty. The last is the one this whole change exists to
    # make loud, and it is the one a bare `test` is silent about — so the container says that it ran
    # at all, and then names each path it cannot find. `$p` and `$rc` are the shell's; the
    # concatenation is single-quoted so PowerShell does not expand them out from under it.
    #
    # Built into its own variable first, and that is load-bearing rather than tidy: `,` binds
    # TIGHTER than `+` in PowerShell, so writing the concatenation inline as the last element of
    # `@($Image, 'sh', '-c', 'echo ' + $sentinel + …)` parses as `($Image,'sh','-c','echo ') +
    # $sentinel + …` — an array of four with four more strings appended, i.e. five argv entries
    # where one was meant. The container then runs `sh -c 'echo '`, which exits 0 with no output, so
    # every form is rejected as "the container never ran" and the gate throws on a healthy box.
    # Measured that way round before this line existed.
    $sentinel = 'linux-gate-probe-ran'
    $quoted = ($expected | ForEach-Object { "'$_'" }) -join ' '
    $probeCommand = 'echo ' + $sentinel + '; rc=0; for p in ' + $quoted +
        '; do [ -f "$p" ] || { echo "missing:$p"; rc=1; }; done; exit $rc'

    $mountProbe += @($Image, 'sh', '-c', $probeCommand)

    $code = 1
    try {
        $answer = ((& docker @mountProbe 2>&1) -join ' ').Trim()
        $code = $LASTEXITCODE
    }
    catch {
        # PowerShell 7.4 promotes a non-zero native exit to a terminating error under
        # `$ErrorActionPreference = 'Stop'`, where this box's host only sets $LASTEXITCODE. Keep the
        # real code when there is one: dropping it here would report `exit 1` for docker's own 125.
        $answer = "$_"
        if ($LASTEXITCODE) {
            $code = $LASTEXITCODE
        }
    }

    $missing = @([regex]::Matches($answer, 'missing:(\S+)') | ForEach-Object { $_.Groups[1].Value })
    $ran = $answer.Contains($sentinel, [System.StringComparison]::Ordinal)

    if ($code -eq 0 -and $ran -and $missing.Count -eq 0) {
        $MountForm = $form
        break
    }

    # One sentence per cause, because the wrong one sends the reader to the wrong file — which is
    # the failure this work item was filed about, one level up.
    #
    # The first says what happened and NOT what it was not. An earlier version added "so this is the
    # daemon or the image rather than the mount", and that clause is false on the path that actually
    # fires here: the sentinel is missing because docker refused the volume spec, which IS the mount.
    # It also prints directly above a PASS — the drive-letter candidate always loses on this box — so
    # it is the one line every contributor who runs the gate reads, and it read as ruling out the mount
    # immediately before docker said the mount was the problem. Do not reintroduce a contrast clause
    # here: the other two branches name themselves, so the three causes stay distinct without one,
    # and docker's own text is already on this line.
    $why = if (-not $ran) {
        "the container never ran (exit ${code}): $answer"
    }
    elseif ($missing.Count -gt 0) {
        'the spec was accepted and the mount came up EMPTY — nothing at ' + ($missing -join ', ')
    }
    else {
        "exit ${code}: $answer"
    }

    $rejected += "$form — $why"
}

foreach ($rejection in $rejected) {
    Write-Host "linux-gate: host paths as $rejection"
}

if (-not $MountForm) {
    # Both paths named, because either can be the unmountable half and nothing outside this script
    # can tell which: TEMP can sit on a drive WSL does not automount while the checkout does not.
    # The per-form lines above are what say which one, or that no container ran at all.
    $probed = "the checkout at '$RepoRoot'"
    if ($RootBundle) {
        $probed += " and the exported root bundle at '$RootBundle'"
    }

    throw 'no host-path form this script knows reaches the docker daemon''s filesystem. The probe ' +
        "mounts $probed, and both a drive-letter path and a WSL automount path were rejected — the " +
        'lines above say which path was missing, or that the container never started. A ' +
        'non-default WSL automount root, a checkout or a TEMP on a drive WSL does not automount, ' +
        'and an image that cannot be pulled all arrive here.'
}

# The engine solution is the one scope that gets build.yml's companion restores and the test-gate
# check afterwards. Both are scope-specific rather than universal: `spec/test-assemblies.json`
# declares the ENGINE's assemblies, so test-gate over any other scope is TRN007 ("results for an
# assembly the manifest does not declare") by construction.
$Engine = if ($Target -eq $Targets['engine']) { '1' } else { '0' }

$arguments = @(
    'run', '--rm',
    '--volume', ((ConvertTo-MountPath -Path $RepoRoot -Form $MountForm) + ':/src:ro'),
    '--volume', "${NugetVolume}:/nuget",
    '--env', 'NUGET_PACKAGES=/nuget',
    '--env', 'DOTNET_CLI_TELEMETRY_OPTOUT=1',
    '--env', 'DOTNET_NOLOGO=1'
)

if ($RootBundle) {
    $arguments += @('--volume', ((ConvertTo-MountPath -Path $RootBundle -Form $MountForm) + ':/host-roots.pem:ro'))
}

$arguments += @(
    $Image,
    'bash', '/src/tools/linux-gate/run-inside.sh',
    $Target, $Configuration, $Filter, $Engine, $Probe
)

Write-Host "linux-gate: $Image, host paths as $MountForm"
& docker @arguments
$exit = $LASTEXITCODE

# A probe is not a verdict on a scope — it never built one — so it does not get a scope's wording.
$what = if ($Probe) { 'the probe' } else { "$Target ($Configuration) on Linux" }

# The exit codes that mean the container never ran what it was handed, so the run has no verdict of
# any kind to give. 125 is `docker run` itself refusing before a container exists — a `--volume`
# spec the daemon will not parse, an image it cannot pull, no disk to unpack it into. 127 is the
# container up and unable to FIND what it was handed — either no `bash` in the image, or a `bash`
# that started and found no `/src/tools/linux-gate/run-inside.sh` to open, which is what an `/src`
# that mounted EMPTY looks like: a bind mount some daemons accept and populate with nothing. 126 is
# the narrower found-but-not-invocable. Under `-Probe` both mean the probe's own command is not in
# the image. Nothing in `run-inside.sh` reaches these three: its failures are `dotnet`'s exit 1, its
# own `exit 1` on a copy that did not work, and — since RE-1104 re-raised it rather than letting
# `set -e` eat it — `tools/test-gate`'s own 1 to 4 (`tools/test-gate/Program.cs`). None of those
# collides with 125/126/127, so a gate that could not read a TRX still lands in the `else` and reads
# as the FAIL it is, rather than as a run that never started.
#
# Keeping them out of the `else` below is the whole point of this branch. RE-569 was every scope of
# this gate exiting 125 on `invalid volume specification` with the divergence banner printed
# underneath it — a docker argument bug wearing the costume of the finding this directory exists to
# produce. A contributor who believes that banner reports a divergence that is not there; the likelier
# reading is the worse one, that the gate is merely broken and the diff can be handed on unmeasured,
# which is the hole b156759c was opened by and this gate was built to close. A run that never
# started is not a divergence and it is not a pass, so it says so by name — and still leaves `$exit`
# non-zero, because "no verdict" is not permission to hand the diff on.
$DidNotStart = @(125, 126, 127)

if ($exit -eq 0) {
    Write-Host "linux-gate: PASS — $what"
}
elseif ($DidNotStart -contains $exit) {
    Write-Host "linux-gate: DID NOT RUN ($exit) — no verdict on $what."
    Write-Host 'linux-gate: nothing was measured, so this is NOT a divergence and NOT a pass. 125 is the'
    Write-Host '            daemon refusing the run itself (a --volume spec it will not parse, an image it'
    Write-Host '            cannot pull); 126/127 are the container unable to invoke the command it was'
    Write-Host '            given — for the gate, an /src that mounted empty. docker''s own message is'
    Write-Host '            above. Fix the invocation and re-run: nothing has been tested on Linux yet.'
}
else {
    Write-Host "linux-gate: FAIL ($exit) — $what"
    if (-not $Probe) {
        Write-Host 'linux-gate: a failure here that Windows does not reproduce is the divergence this gate exists to find.'
    }
}

exit $exit
