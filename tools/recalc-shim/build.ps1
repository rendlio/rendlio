#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds `native/rendlio-recalc-shim` inside a pinned Rust container and drops the library into
    `artifacts/native/<rid>/`.

.DESCRIPTION
    This box has no Rust toolchain and none is being added (ADR-003: Rust components are consumed as
    pre-built native libraries, never built in-tree by the .NET loop). So the build happens in a
    container, from a COPY made inside it, with the checkout mounted read-only — the pattern
    `tools/linux-gate/linux-gate.ps1` establishes and for the reason its README gives about its own
    container: a build that can write into the tree can leave root-owned artefacts a later Windows
    gate reads, and `bin/`/`obj/` written by a Linux build is a stale-verdict machine.

    `tools/recalc-shim/README.md` carries the rest — what the ABI is, which gate consumes the
    artefact, and why the win-x64 library this script produces is NOT the one that ships.

.PARAMETER Rid
    `win-x64` (default, the local loop's host), `linux-x64`, `linux-arm64`, or `all` for the three
    a Linux container can link. `osx-arm64` is NOT buildable here — see the ADR-019 note below.

.PARAMETER Image
    The Rust image. Pinned by tag rather than floated, for the reason every other pin in this repo
    is pinned.

.PARAMETER Check
    Also run `cargo fmt --check` and `cargo clippy -- -D warnings`. These are the crate's own style
    and lint gate: `dotnet format` cannot see a `.rs` file, and `RepoEncodingHygieneTests` sweeps
    for a BOM rather than for layout. The `native-shim` job in `.github/workflows/build.yml` runs
    the same two.

.PARAMETER Regenerate
    Also rewrite `Cargo.lock` and `cargo-licences.json` from the resolve the build performed, and
    the notice bill with them (see -Notices). Off by default: those two files are the licence gate's
    INPUTS (`spec/dependency-policy.json`'s `nativeComponents` entry names both), so regenerating
    them silently would turn a supply-chain record into a build output. Use it when a bump is
    intended, and expect the gate to demand the attestation move with it.

.PARAMETER Notices
    Also rewrite `native/rendlio-recalc-shim/THIRD-PARTY-NOTICES.txt` — the notice-retention bill
    ADR-019 §What ships where makes owed the day an artefact carries this library, which is the day
    `release.yml` starts building it. Harvested from the crate sources cargo unpacked while
    building, never written by hand; `tools/recalc-shim/harvest-notices.sh` is the container half
    and `README.md` §7 the argument. Implied by -Regenerate, because a bump moves the bill.

.EXAMPLE
    pwsh -File tools/recalc-shim/build.ps1
    pwsh -File tools/recalc-shim/build.ps1 -Rid all -Check
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'linux-x64', 'linux-arm64', 'all')]
    [string] $Rid = 'win-x64',

    [string] $Image = 'rust:1.98-bookworm',

    [switch] $Check,

    [switch] $Regenerate,

    [switch] $Notices
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$CrateRoot = Join-Path $RepoRoot 'native' 'rendlio-recalc-shim'
$OutputRoot = Join-Path $RepoRoot 'artifacts' 'native'

if (-not (Test-Path (Join-Path $CrateRoot 'Cargo.toml'))) {
    throw "no crate at '$CrateRoot'. ADR-019 decision 10 fixes the shim's sources there, and " +
        'three separate things agree on that one path: the `nativeComponents` register''s ' +
        '`cargoLock`, `.github/dependabot.yml`''s `cargo` `directory:`, and this script.'
}

# Each RID and the Rust target triple that produces it, plus the Debian cross-toolchain the linker
# comes from. ADR-019 §Cross-RID build measured all five targets in this image:
#
#   x86_64-unknown-linux-gnu    linux-x64     OK, 235 s
#   aarch64-unknown-linux-gnu   linux-arm64   OK, 260 s
#   x86_64-pc-windows-gnu       win-x64       OK, 285 s   (GNU ABI)
#   x86_64-pc-windows-msvc      win-x64       FAILED — `linker `link.exe` not found`
#   aarch64-apple-darwin        osx-arm64     FAILED — `linking with `cc` failed`
#
# Both failures are linker AVAILABILITY, not compilation: every crate compiled and
# `rustup target add` succeeded for all five. That is a property of building Rust on Ubuntu, not of
# the engine, and it is why ADR-019 decision 8 makes CI a matrix over three RUNNER operating
# systems instead of one cross-linking toolchain.
#
# **So win-x64 here is the `-gnu` ABI, and CI's win-x64 is `-msvc`. They are not interchangeable,
# and this script never produces a shippable win-x64.** ADR-019 §Cross-RID build refuses a GNU-ABI
# `.dll` for release explicitly ("a licence ADR is the wrong place to take a runtime-ABI risk, and
# win-x64 is the wrong RID to take it on"). What makes the `-gnu` build fit for the LOCAL loop is
# that the ABI this crate exports crosses nothing a mixed CRT would spoil: every buffer is
# allocated by Rust and freed by Rust through `rendlio_recalc_v1_free`, no `FILE*`, no `errno` and
# no C++ object crosses the boundary. `abi.txt`, written beside the artefact below, records which
# one a given directory holds so nothing downstream has to guess.
$Targets = @{
    'win-x64'     = @{ Triple = 'x86_64-pc-windows-gnu'; Apt = 'g++-mingw-w64-x86-64'; Library = 'rendlio_recalc_shim.dll'; Abi = 'gnu' }
    'linux-x64'   = @{ Triple = 'x86_64-unknown-linux-gnu'; Apt = ''; Library = 'librendlio_recalc_shim.so'; Abi = 'gnu' }
    'linux-arm64' = @{ Triple = 'aarch64-unknown-linux-gnu'; Apt = 'g++-aarch64-linux-gnu'; Library = 'librendlio_recalc_shim.so'; Abi = 'gnu' }
}

$Wanted = if ($Rid -eq 'all') { @('win-x64', 'linux-x64', 'linux-arm64') } else { @($Rid) }

# -- the host's trusted roots, for a box whose HTTPS is scanned ---------------------------------
#
# `tools/linux-gate/linux-gate.ps1`'s `$RootBundle` block, verbatim but for the filename: two lanes
# can run at once and must not write the same bundle. Duplicated rather than extracted for the
# reason `ConvertTo-MountPath` and the probe below are duplicated — two scripts, one caller each.
#
# This lane needs it as much as that one does, and for a stricter reason. The `rust:` image ships a
# MINIMAL toolchain — `rustup component list --installed` is cargo, rust-std and rustc — so -Check
# always DOWNLOADS rustfmt and clippy, every cross target is a download, and cargo fetches the whole
# crate graph. Where HTTPS is intercepted all three are handed a certificate reissued by a local
# scanning proxy whose root only the Windows store carries: `rustup` dies `invalid peer certificate:
# UnknownIssuer` and cargo dies `OpenSSL verify result: unable to get local issuer certificate
# (20)`. Exporting the machine's roots makes the container's view of the network the host's view —
# the same interception, verified the same way, and no authority the host was not already trusting.
#
# Measured cold for RE-1316, three arms, a fresh container and no cargo or rustup cache in each:
# with nothing mounted all three commands fail; with these two variables all three pass; and
# `update-ca-certificates` over the same bundle also passes and is heavier. That is recorded
# rather than assumed because `rustup` is a **rustls**
# client while `SSL_CERT_FILE` is an OpenSSL convention — this rustup build honours it anyway, which
# is a property of the image tag pinned above and not a promise of the rustls project.
#
# No flag guards it, deliberately. A hook that a developer behind an inspecting proxy has to
# remember to pass is a hook that fires after the failure rather than before it; on a box that
# intercepts nothing the bundle is inert, because the roots it carries are ones the image already
# trusts or ones nothing in the build meets. The bundle goes to TEMP, never into the repo, and is
# rewritten every run.
$RootBundle = Join-Path ([System.IO.Path]::GetTempPath()) 'rendlio-recalc-shim-host-roots.pem'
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
    Write-Host "recalc-shim: could not export the host's trusted roots ($_) — the container keeps its own."
    $RootBundle = $null
}

# -- the daemon, and the host-path form it takes ------------------------------------------------
#
# Both checks are `tools/linux-gate/linux-gate.ps1`'s, for the same measured reasons its README
# §4 records: the daemon on the development boxes is Rancher Desktop's WSL2 distribution, reached over a
# named pipe, and it performs no Windows-path translation — so a drive-letter path is refused with
# `invalid volume specification` before a container exists. `/c/Users/…`, the MSYS form, is worse
# than refused: the spec is ACCEPTED and the mount comes up EMPTY, which is why the form is probed
# on content rather than guessed from `docker info`.
try {
    $serverOs = ((& docker version --format '{{.Server.Os}}' 2>&1) -join ' ').Trim()
}
catch {
    $serverOs = "docker is not on PATH: $($_.Exception.Message)"
}

if ($LASTEXITCODE -ne 0 -or -not $serverOs) {
    throw "docker is not answering ($serverOs). This script needs a running Linux-container " +
        'daemon; there is no Rust toolchain on this machine and ADR-003 is why none is being added.'
}

if ($serverOs -ne 'linux') {
    throw "the docker daemon is serving '$serverOs' containers, not 'linux'. Switch it to Linux " +
        'containers and run again.'
}

function ConvertTo-MountPath {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [ValidateSet('drive-letter', 'wsl-automount')] [string] $Form
    )

    $slashed = $Path.Replace('\', '/')
    if ($Form -eq 'wsl-automount' -and $slashed -match '^([A-Za-z]):/(.*)$') {
        return "/mnt/$($Matches[1].ToLowerInvariant())/$($Matches[2])"
    }

    return $slashed
}

$MountForm = $null
foreach ($form in @('drive-letter', 'wsl-automount')) {
    $mountProbe = @(
        'run', '--rm',
        '--volume', ((ConvertTo-MountPath -Path $RepoRoot -Form $form) + ':/probe:ro')
    )
    $expected = @('/probe/native/rendlio-recalc-shim/Cargo.toml')

    # The bundle is probed as well as the checkout, and `linux-gate.ps1` probes its own for the
    # reason its README §4 records: a FILE bind mount whose host side the daemon cannot resolve is
    # not refused — it comes up as an empty DIRECTORY, and `[ -f /host-roots.pem ]` in the script
    # below then skips it in silence, so the lane dies on the certificate error the mount existed
    # to prevent. One form reaching the crate does not settle it, because TEMP and the checkout can
    # sit on different drives.
    if ($RootBundle) {
        $mountProbe += @('--volume', ((ConvertTo-MountPath -Path $RootBundle -Form $form) + ':/probe-roots.pem:ro'))
        $expected += '/probe-roots.pem'
    }

    # The command is built into its own variable first, and that is load-bearing rather than tidy:
    # `,` binds TIGHTER than `+` in PowerShell, so writing the concatenation inline as the last
    # element of `@($Image, 'sh', '-c', 'echo ' + $sentinel + …)` parses as
    # `($Image,'sh','-c','echo ') + $sentinel + …` — argv entries where one string was meant, and
    # the container then runs a truncated script. `linux-gate.ps1` met that before this line
    # existed and its comment says so.
    #
    # The sentinel is what keeps that truncation from reading as a PASS. `sh -c 'echo '` exits 0
    # with no output, so a form accepted on the exit code alone would be accepted with nothing
    # verified at all, and the build would then mount an empty `/src`. A form is taken only when
    # the sentinel comes back, no path reported itself missing, and the exit is zero — the three
    # questions README §2 says an exit code on its own cannot separate.
    $sentinel = 'recalc-shim-probe-ran'
    $quoted = ($expected | ForEach-Object { "'$_'" }) -join ' '
    $probeCommand = 'echo ' + $sentinel + '; rc=0; for p in ' + $quoted +
        '; do [ -f "$p" ] || { echo "missing:$p"; rc=1; }; done; exit $rc'
    $mountProbe += @($Image, 'sh', '-c', $probeCommand)

    # Captured rather than discarded: this loop now rejects a form for three different reasons, and
    # which one fired is the whole diagnosis. The try/catch is `linux-gate.ps1`'s — a native
    # command's redirected stderr can surface as a terminating error under
    # `$ErrorActionPreference = 'Stop'`, and a probe that throws would make a recoverable form
    # failure fatal.
    $answer = ''
    $code = 1
    try {
        $answer = ((& docker @mountProbe 2>&1) -join ' ').Trim()
        $code = $LASTEXITCODE
    }
    catch {
        # Keep the real code when there is one, which is `linux-gate.ps1`'s rule and its comment's
        # reason: dropping it reports `exit 1` for docker's own 125 — `invalid volume
        # specification`, which is exactly how a drive-letter path loses against a WSL daemon. A
        # fabricated `exit 1` is the failure this whole change exists to stop printing.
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

    # One sentence per outcome the probe can tell apart, because the wrong one sends the reader to
    # the wrong file — which is this work item's own failure, one level up. Each branch names what
    # happened rather than what it was not. Note that the first sentence covers TWO of README §2's
    # three causes: an image that would not pull and a spec the daemon refused both leave no
    # sentinel, and what separates them is docker's own text, which rides along on the line.
    $why = if (-not $ran) {
        "the container never ran (exit ${code}): $answer"
    }
    elseif ($missing.Count -gt 0) {
        'the spec was accepted and the mount came up EMPTY — nothing at ' + ($missing -join ', ')
    }
    else {
        "exit ${code}: $answer"
    }

    Write-Host "recalc-shim: host paths as $form — $why"
}

if (-not $MountForm) {
    throw 'no host-path form this script knows reaches the docker daemon''s filesystem. Both a ' +
        'drive-letter path and a WSL automount path failed to produce a readable ' +
        'native/rendlio-recalc-shim/Cargo.toml, or a readable root bundle beside it. A non-default ' +
        'WSL automount root, a checkout on a drive WSL does not automount, a TEMP directory on ' +
        'another such drive, and an image that cannot be pulled all arrive here. The `missing:` ' +
        'paths printed above say which.'
}

# The cargo home and the target directory are a NAMED VOLUME, never a bind mount of the checkout:
# a `target/` inside the tree is the build output `.gitignore` and the hygiene sweep both exclude,
# and a bind-mounted Windows directory is the slowest filesystem available to the container anyway.
# The volume survives between runs, so only a cold one pays the ~5-minute download and compile.
$CacheVolume = 'rendlio-recalc-shim-cargo'
& docker volume create $CacheVolume | Out-Null

New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

$aptPackages = @($Wanted | ForEach-Object { $Targets[$_].Apt } | Where-Object { $_ }) -join ' '
$triples = @($Wanted | ForEach-Object { $Targets[$_].Triple }) -join ' '
$components = if ($Check) { 'rustfmt clippy' } else { '' }
# `--locked` is off exactly when a bump is being taken. Everywhere else a build that would REWRITE
# the lock must fail instead: the committed lock is the licence gate's input, and a build that
# quietly re-resolved it would turn a supply-chain record into a build output.
$lockFlag = if ($Regenerate) { '' } else { '--locked' }
# NOT `$regenerate`: PowerShell variable names are case-insensitive, so that name IS the
# `[switch] $Regenerate` parameter, and assigning '' to it fails the parameter's declared type
# before a single statement of this script runs — "Cannot convert the "" value of type
# System.String to type System.Management.Automation.SwitchParameter", with no output and no line
# number to say where. Measured here the hard way.
$regenerateFlag = if ($Regenerate) { '1' } else { '' }
# A bump moves the notice bill, so -Regenerate implies -Notices. The reverse does not hold: the
# bill can be re-derived from an unchanged lock, and that is how a reviewer checks the committed
# file is still what the sources say without also re-resolving the tree.
$harvestNotices = $Notices -or $Regenerate
$noticesFlag = if ($harvestNotices) { '1' } else { '' }

# `set -e` plus one heredoc, so a failure anywhere inside is this script's failure. The copy is
# made INSIDE the container (`cp -r /src/native /build`) precisely so the read-only mount can stay
# read-only: cargo writes a lock file and a `target/` and neither may land in the checkout.
$script = @"
set -e
# The host's trusted roots, when the export above produced them, and first because everything
# below reaches the network. APPENDED to the image's own bundle rather than replacing it, so the
# container trusts everything it already did plus whatever the host does.
# tools/linux-gate/run-inside.sh sets the same two variables for the same reason.
if [ -f /host-roots.pem ]; then
  cat /etc/ssl/certs/ca-certificates.crt /host-roots.pem > /tmp/ca-bundle.pem
  export SSL_CERT_FILE=/tmp/ca-bundle.pem
  export CURL_CA_BUNDLE=/tmp/ca-bundle.pem
  echo "recalc-shim: trusting the host root store as well as the image's"
fi
if [ -n "$aptPackages" ]; then
  apt-get update -qq > /dev/null
  apt-get install -y -qq $aptPackages > /dev/null
fi
# NOT "> /dev/null 2>&1", which is what these two lines were. Under set -e any rustup failure
# killed the container with no output at all, and this script's own closing message -- "the
# container's own output above says where" -- was false by construction for exactly the two
# commands whose output it suppressed. RE-1316 met that: a TLS-scanned box presented as a bare
# exit 1, and reading the error rustup had already printed cost a separate container. BOTH streams
# are still captured while they succeed, which is what the redirect was for -- rustup writes its
# download progress to stderr, so dropping stdout alone would have suppressed nothing; the log is
# what a failure hands back.
if [ -n "$components" ]; then
  rustup component add $components > /tmp/rustup.log 2>&1 || { cat /tmp/rustup.log >&2; exit 1; }
fi
for t in $triples; do
  rustup target add "`$t" > /tmp/rustup.log 2>&1 || { cat /tmp/rustup.log >&2; exit 1; }
done

cp -r /src/native/rendlio-recalc-shim /build
cd /build

if [ -n "$components" ]; then
  echo '== cargo fmt --check =='
  cargo fmt --check
  echo '== cargo clippy -D warnings =='
  cargo clippy --all-targets $lockFlag -- -D warnings
fi

echo '== cargo test =='
cargo test $lockFlag

# The feature posture ADR-019 decision 2 fixes, asserted rather than trusted. Three of the four
# features drag a crate in and would fail the licence gate by name; `system-clock` is the one whose
# whole point is that it adds NO crate, so re-enabling it leaves Cargo.lock byte-identical and
# nothing downstream notices — while FS-11 §5.4's "the injected clock is the only clock" and
# decision 3 both quietly stop being true. This is the only gate under that claim.
echo '== feature posture (ADR-019 decision 2) =='
cargo tree -e features $lockFlag > /tmp/features.txt
# The control, because a grep that finds nothing passes: this reads cargo's own spelling of a
# feature node, so if that spelling ever changes the check says so instead of going quiet.
grep -q ' feature "' /tmp/features.txt || {
  echo "cargo tree no longer spells feature nodes as '<pkg> feature \"<name>\"'; this check reads that spelling and would pass on anything" >&2
  exit 1
}
for f in json csv system-clock xlsx-recalc; do
  if grep -q "formualizer-workbook feature \"`$f\"" /tmp/features.txt; then
    echo "the '`$f' feature of formualizer-workbook is ENABLED. ADR-019 decision 2 requires all four off: three of them link a crate whose licence is not on spec/dependency-policy.json's allow-list, and system-clock would give the engine an ambient clock beside the injected one (FS-11 5.4, decision 3)." >&2
    exit 1
  fi
done
echo 'the four features ADR-019 decision 2 names are off'

for t in $triples; do
  echo "== cargo build --release --target `$t =="
  cargo build --release $lockFlag --target "`$t"
done

if [ -n "$regenerateFlag" ]; then
  cp /build/Cargo.lock /out/Cargo.lock.regenerated
  cargo metadata --format-version 1 > /out/metadata.json
fi

if [ -n "$noticesFlag" ]; then
  echo '== notice bill =='
  bash /src/tools/recalc-shim/harvest-notices.sh /out/attested.tsv /out/notices
fi
"@

# Two mounts: the checkout read-only, and a writable staging directory under `artifacts/` (which is
# git-ignored) for everything the run hands back.
#
# Beside `$OutputRoot` and deliberately NOT inside it. `src/Rendlio.Recalc/Rendlio.Recalc.csproj`
# globs `artifacts/native/**` into `runtimes/%(RecursiveDir)native/`, so a staging directory under
# that root is one `throw` away from being read as a RID: a failure between the copy-out below and
# the `Move-Item` after it would leave a library in it, and the next `dotnet build` would lay down
# `runtimes/.staging/<rid>/native/<lib>` without a word. The teardown at the end of this script
# cannot close that on its own — it runs after every `throw` site, not before one.
$staging = Join-Path $RepoRoot 'artifacts' 'recalc-shim-staging'
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
New-Item -ItemType Directory -Force -Path $staging | Out-Null

if ($harvestNotices) {
    # The roster the harvest covers is the REGISTER's, not the lock's. Both describe the same crate
    # set — `licence-gate` fails DEP003/DEP010/DEP018 the moment they diverge — and taking it from
    # the register is what makes the bill and the attestation one record: a crate the register
    # forgot cannot quietly acquire a notice here, and the `licence` column is the branch actually
    # relied on rather than the whole declared disjunction.
    $policy = Get-Content -Raw (Join-Path $RepoRoot 'spec' 'dependency-policy.json') | ConvertFrom-Json
    $entry = @($policy.nativeComponents | Where-Object { $_.id -eq 'rendlio-recalc-shim' })
    if ($entry.Count -ne 1) {
        throw "spec/dependency-policy.json has $($entry.Count) nativeComponents entries with id " +
            "'rendlio-recalc-shim'; the notice bill is generated from exactly one."
    }

    $roster = $entry[0].crates | ForEach-Object { "$($_.name)-$($_.version)`t$($_.licence)" }
    [System.IO.File]::WriteAllText((Join-Path $staging 'attested.tsv'), (($roster -join "`n") + "`n"))
}

$arguments = @(
    'run', '--rm',
    '--volume', ((ConvertTo-MountPath -Path $RepoRoot -Form $MountForm) + ':/src:ro'),
    '--volume', ((ConvertTo-MountPath -Path $staging -Form $MountForm) + ':/out'),
    '--volume', "${CacheVolume}:/scratch",
    '--env', 'CARGO_HOME=/scratch/cargo-home',
    '--env', 'CARGO_TARGET_DIR=/scratch/target'
)

# This run only. It is the one that downloads components, cross targets and the crate graph; the
# copy-out below reads a volume the build already filled and touches no network.
if ($RootBundle) {
    $arguments += @('--volume', ((ConvertTo-MountPath -Path $RootBundle -Form $MountForm) + ':/host-roots.pem:ro'))
}

$arguments += @($Image, 'bash', '-c', $script)

Write-Host "recalc-shim: $Image, host paths as $MountForm, RIDs $($Wanted -join ', ')"
& docker @arguments
$exit = $LASTEXITCODE

if ($exit -ne 0) {
    if ($exit -eq 125) {
        throw "docker run itself refused before a container existed (exit 125) — a --volume spec " +
            'the daemon would not take. The mount probe above passed, so this is a different ' +
            'path: most likely the staging directory.'
    }

    throw "the shim build failed (exit $exit). The container's own output above says where."
}

# The artefacts, out of the container's target directory and into `artifacts/native/<rid>/`, which
# is what `src/Rendlio.Recalc/Rendlio.Recalc.csproj` globs into `runtimes/<rid>/native/`.
foreach ($rid in $Wanted) {
    $target = $Targets[$rid]
    $destination = Join-Path $OutputRoot $rid
    New-Item -ItemType Directory -Force -Path $destination | Out-Null

    $copy = @(
        'run', '--rm',
        '--volume', ((ConvertTo-MountPath -Path $staging -Form $MountForm) + ':/out'),
        '--volume', "${CacheVolume}:/scratch",
        $Image,
        'bash', '-c',
        "set -e; mkdir -p /out/$rid; cp /scratch/target/$($target.Triple)/release/$($target.Library) /out/$rid/"
    )

    & docker @copy
    if ($LASTEXITCODE -ne 0) {
        throw "the $rid build produced no $($target.Library) at " +
            "target/$($target.Triple)/release/. The build step reported success, so this is a " +
            'name or a target-triple mismatch rather than a compile failure.'
    }

    Move-Item -Force (Join-Path $staging $rid $target.Library) (Join-Path $destination $target.Library)

    # The ABI marker. A `-gnu` win-x64 `.dll` and an `-msvc` one are the same filename and not the
    # same artefact (see $Targets above), so which one a directory holds is written down rather
    # than inferred from where it came from.
    $marker = "rid=$rid`ntriple=$($target.Triple)`nabi=$($target.Abi)`nbuilt-by=tools/recalc-shim/build.ps1`n"
    if ($rid -eq 'win-x64') {
        $marker += "note=GNU ABI, local loop only. CI builds the shipping win-x64 on windows-latest with the MSVC toolchain (ADR-019 decision 8).`n"
    }

    [System.IO.File]::WriteAllText((Join-Path $destination 'abi.txt'), $marker)

    $library = Join-Path $destination $target.Library
    $size = (Get-Item $library).Length
    Write-Host "recalc-shim: $rid -> $library ($size bytes, $($target.Abi) ABI)"
}

if ($Regenerate) {
    $regenerated = Join-Path $staging 'Cargo.lock.regenerated'
    if (Test-Path $regenerated) {
        Move-Item -Force $regenerated (Join-Path $CrateRoot 'Cargo.lock')
        Write-Host 'recalc-shim: Cargo.lock rewritten — the licence gate now wants the attestation moved with it.'
    }

    $metadata = Join-Path $staging 'metadata.json'
    if (Test-Path $metadata) {
        # The shape `cargo license --json` writes, produced from `cargo metadata` so that neither
        # this repo nor its CI gains a tool whose own supply chain nothing polices (ADR-007's rule,
        # applied to the gate's input rather than to the gate). Registry and git packages only —
        # the same distinction `NativeComponentScanner` draws when it reads the lock, because a
        # `[[package]]` with no `source` is the shim's own crate and not a dependency to attest.
        $rows = Get-Content -Raw $metadata | ConvertFrom-Json | ForEach-Object { $_.packages } |
            Where-Object { $_.source } |
            ForEach-Object { [ordered]@{ name = $_.name; version = $_.version; license = if ($_.license) { $_.license } else { '' } } } |
            Sort-Object { "$($_.name)/$($_.version)" }

        $json = ($rows | ConvertTo-Json -Depth 3) + "`n"
        [System.IO.File]::WriteAllText((Join-Path $CrateRoot 'cargo-licences.json'), $json)
        Write-Host 'recalc-shim: cargo-licences.json rewritten.'
    }
}

if ($harvestNotices) {
    $harvest = Join-Path $staging 'notices'
    if (-not (Test-Path (Join-Path $harvest 'roster.tsv'))) {
        throw 'the notice harvest produced no roster. The container step above says why.'
    }

    $rosterRows = @(Get-Content (Join-Path $harvest 'roster.tsv') | Where-Object { $_ } | ForEach-Object {
            $cells = $_ -split "`t"
            [pscustomobject]@{ Crate = $cells[0]; Branch = $cells[1]; Ids = @($cells[2] -split ' ' | Where-Object { $_ }) }
        })
    $uses = @(Get-Content (Join-Path $harvest 'uses.tsv') | Where-Object { $_ } | ForEach-Object {
            $cells = $_ -split "`t"
            [pscustomobject]@{ Id = $cells[0]; Branch = $cells[1]; Crate = $cells[2]; File = $cells[3] }
        })
    $missing = @(Get-Content (Join-Path $harvest 'missing.tsv') | Where-Object { $_ } | ForEach-Object {
            $cells = $_ -split "`t"
            [pscustomobject]@{ Crate = $cells[0]; Branch = $cells[1] }
        })

    $rule = '-' * 80
    $lines = [System.Collections.Generic.List[string]]::new()
    $add = { param($text) $lines.Add([string]$text) }

    & $add 'Rendlio Sheets'
    & $add 'Third-party notices for rendlio-recalc-shim, the native formula-engine library'
    & $add ''
    & $add 'This file covers ONE artefact: the rendlio_recalc_shim library that ships as'
    & $add 'runtimes/<rid>/native/ inside every Rendlio Sheets distribution that carries it'
    & $add '(FS-11 section 5.3). It is a Rust cdylib authored by Rendlio over the Formualizer'
    & $add 'formula engine, and the crates below are compiled INTO it -- so they are in no'
    & $add 'package manifest, no dependency graph a scanner walks, and no other notice file.'
    & $add ''
    & $add "Upstream engine: $($entry[0].upstreamUrl)"
    & $add "Pinned at:       $($entry[0].upstreamTag), tag object $($entry[0].upstreamCommit)"
    & $add "Branch relied on: $($entry[0].licence), where the engine offers a choice."
    & $add 'The record of that election, with both texts read from the published tarballs and'
    & $add 'from the repository at the tag and compared byte for byte, is'
    & $add 'docs/adr/019-external-formula-engine-formatting-evaluation.md.'
    & $add ''
    & $add 'No version numbers here, for the reason the repository NOTICE gives: every version'
    & $add 'repeated is a second place a bump has to reach, and the copy that gets missed is'
    & $add 'the one that lies. Versions ship with each release in the CycloneDX SBOM, which'
    & $add 'carries one pkg:cargo/<name>@<version> component per crate below.'
    & $add ''
    & $add 'Nothing here is written by hand. tools/recalc-shim/build.ps1 -Notices harvests it'
    & $add 'from the crate sources cargo unpacked while building, over the roster in'
    & $add 'spec/dependency-policy.json that tools/licence-gate holds against the lock file --'
    & $add 'so a crate the register forgot cannot acquire a notice here, and a crate the lock'
    & $add 'adds cannot ship without one.'
    & $add ''
    & $add 'Texts are deduplicated by CONTENT, not by licence id, and that is a measurement'
    & $add 'rather than a convenience: stripping every copyright line and collapsing whitespace'
    & $add 'still leaves six distinct MIT permission bodies in this tree, and the Apache-2.0'
    & $add 'copies differ in their appendix boilerplate. Each crate is therefore listed against'
    & $add 'the text it actually published, and identical bytes are carried once.'

    if ($missing.Count -gt 0) {
        & $add ''
        & $add "$($missing.Count) crates publish no licence text of their own, and that is recorded"
        & $add 'rather than passed over. Each is listed in section 1 with no text id; the licence'
        & $add 'its manifest declares is in spec/dependency-policy.json, and the licence body is'
        & $add 'the one reproduced below for that same id.'
    }

    & $add ''
    & $add $rule
    & $add "1. The crates ($($rosterRows.Count)), and the texts each one's notice is in"
    & $add $rule
    & $add ''
    & $add 'The resolve graph, which is deliberately a superset of what links on any one target:'
    & $add 'attesting more than links is the conservative direction, and it is the direction the'
    & $add 'licence gate reads the lock in.'
    & $add ''

    $crateColumn = ($rosterRows | ForEach-Object { $_.Crate.Length } | Measure-Object -Maximum).Maximum
    $branchColumn = ($rosterRows | ForEach-Object { $_.Branch.Length } | Measure-Object -Maximum).Maximum
    foreach ($row in $rosterRows) {
        $ids = if ($row.Ids.Count -gt 0) { $row.Ids -join ' ' } else { '(no text published)' }
        & $add ("    {0}  {1}  {2}" -f $row.Crate.PadRight($crateColumn), $row.Branch.PadRight($branchColumn), $ids)
    }

    & $add ''
    & $add $rule
    & $add "2. The texts ($(@($uses | Select-Object -ExpandProperty Id -Unique).Count) distinct), verbatim"
    & $add $rule

    foreach ($id in @($uses | Select-Object -ExpandProperty Id -Unique | Sort-Object { $_ } -CaseSensitive)) {
        $carriers = @($uses | Where-Object { $_.Id -eq $id })
        $branches = @($carriers | Select-Object -ExpandProperty Branch -Unique | Sort-Object { $_ } -CaseSensitive) -join ', '
        $files = @($carriers | Select-Object -ExpandProperty File -Unique | Sort-Object { $_ } -CaseSensitive) -join ', '

        & $add ''
        & $add "--- $id --- $branches --- published as $files by $($carriers.Count) crate(s):"
        & $add ''
        foreach ($carrier in @($carriers | Sort-Object { $_.Crate } -CaseSensitive)) {
            & $add "    $($carrier.Crate)"
        }
        & $add ''

        # Verbatim, and read as bytes rather than as lines so a text that ends without a newline
        # cannot swallow the separator of the next one.
        $text = [System.IO.File]::ReadAllText((Join-Path $harvest 'texts' $id))
        & $add ($text.TrimEnd("`r", "`n") -replace "`r`n", "`n")
    }

    & $add ''

    # NOT `$notices`: PowerShell variable names are case-insensitive, so that name IS the
    # `[switch] $Notices` parameter and assigning a path to it fails the parameter's declared type
    # — the same trap `$regenerateFlag` above is named around, met a second time in the same file.
    $noticesPath = Join-Path $CrateRoot 'THIRD-PARTY-NOTICES.txt'
    # LF, explicitly: `.gitattributes` normalises every text file in this repo to LF, so a CRLF
    # write here would round-trip differently on the next checkout and show as churn nobody made.
    [System.IO.File]::WriteAllText($noticesPath, ($lines -join "`n") + "`n")
    Write-Host "recalc-shim: THIRD-PARTY-NOTICES.txt rewritten — $($rosterRows.Count) crates, $(@($uses | Select-Object -ExpandProperty Id -Unique).Count) distinct texts, $((Get-Item $noticesPath).Length) bytes."
}

Remove-Item -Recurse -Force $staging -ErrorAction SilentlyContinue

Write-Host ''
Write-Host 'recalc-shim: done. `dotnet build rendlio.sln` now copies these into'
Write-Host '             bin/<Configuration>/<TFM>/runtimes/<rid>/native/ (FS-11 §5.3).'
