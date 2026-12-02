#!/bin/bash
#
# Harvests the notice-retention bill for `native/rendlio-recalc-shim`'s crate tree, from the crate
# sources cargo unpacked into CARGO_HOME while building. Runs INSIDE the container
# `tools/recalc-shim/build.ps1` starts, after the build, and writes into the staging mount; that
# script assembles `THIRD-PARTY-NOTICES.txt` from what lands there. `tools/recalc-shim/README.md`
# §7 is the argument for why the bill is generated from the sources rather than written by hand.
#
#   $1  the crate roster, one `<name>-<version>\t<attested branch>` row per line — written from
#       `spec/dependency-policy.json`'s `nativeComponents` entry, so the bill covers exactly what
#       the licence gate attests and a crate the register forgot cannot quietly acquire a notice.
#   $2  the output directory.
#
# What it writes there:
#   texts/<id>   every DISTINCT licence text, verbatim, named by the first 12 hex of its SHA-256
#   uses.tsv     <id>\t<branch>\t<crate>\t<the filename it was read from>
#   roster.tsv   <crate>\t<branch>\t<the ids that crate owes>
#   missing.tsv  <crate>\t<branch> for a crate whose published tarball carries no text at all
#
# Deduplicated by CONTENT, not by SPDX id, and that is the measurement this file exists to make.
# ADR-019 §What ships where reads the bill as "four distinct texts across 103 crates ... plus each
# crate's own copyright line", which would be right if every MIT crate carried one permission body
# with a different copyright line on top. Measured over this tree it is not: stripping every
# copyright line and collapsing whitespace still leaves SIX distinct MIT bodies and the Apache-2.0
# copies differ in their appendix boilerplate. So each crate's own text is reproduced as the crate
# published it, and identical bytes are carried once.
set -e

roster_in=$1
out=$2

if [ ! -f "$roster_in" ]; then
  echo "harvest-notices: no roster at '$roster_in'" >&2
  exit 2
fi

# One registry directory per index; the shim resolves everything from crates.io, so a second one
# here means a dependency arrived from somewhere the register does not describe.
registries=$(ls -d "${CARGO_HOME:-$HOME/.cargo}"/registry/src/*/ 2>/dev/null | wc -l)
if [ "$registries" != "1" ]; then
  echo "harvest-notices: expected exactly one registry under CARGO_HOME, found $registries" >&2
  exit 2
fi
R=$(ls -d "${CARGO_HOME:-$HOME/.cargo}"/registry/src/*/)

work=/tmp/harvest-notices
rm -rf "$work"
mkdir -p "$work/texts"
: > "$work/roster.tsv"
: > "$work/uses.tsv"
: > "$work/missing.tsv"

# The filenames an upstream may put a given branch's text under, in preference order. Cargo fixes
# no convention, so this list is what this tree actually uses (`LICENSE-MIT` 100 times,
# `license-mit` 7, and six other spellings) rather than a guess at what one might.
candidates() {
  case "$1" in
    MIT)          echo "LICENSE-MIT license-mit LICENSE-MIT.txt LICENSE.txt LICENSE.md LICENSE COPYING" ;;
    Apache-2.0)   echo "LICENSE-APACHE license-apache-2.0 LICENSE-Apache LICENSE-APACHE.txt LICENSE.txt LICENSE.md LICENSE COPYING" ;;
    BSD-2-Clause) echo "LICENSE-BSD LICENSE.txt LICENSE COPYING" ;;
    CC0-1.0)      echo "LICENSE LICENSE.txt LICENSE.md COPYING" ;;
    Unicode-3.0)  echo "LICENSE-UNICODE LICENSE-Unicode" ;;
    *)            echo "" ;;
  esac
}

keep() {
  local file=$1 branch=$2 crate=$3
  local id
  id=$(sha256sum "$file" | cut -c1-12)
  if [ ! -f "$work/texts/$id" ]; then cp "$file" "$work/texts/$id"; fi
  printf '%s\t%s\t%s\t%s\n' "$id" "$branch" "$crate" "$(basename "$file")" >> "$work/uses.tsv"
  echo "$id"
}

while IFS=$'\t' read -r crate branch; do
  [ -n "$crate" ] || continue
  crate=${crate%$'\r'}
  branch=${branch%$'\r'}
  dir="$R/$crate"
  if [ ! -d "$dir" ]; then
    echo "harvest-notices: the register attests '$crate', which cargo did not unpack" >&2
    exit 2
  fi

  ids=""
  # A conjunction keeps every conjunct: `MIT AND Unicode-3.0` owes both texts, which is the case
  # ADR-017 added `Unicode-3.0` to the allow-list for.
  for part in $(echo "$branch" | sed 's/ AND /\n/g'); do
    found=""
    for name in $(candidates "$part"); do
      if [ -f "$dir/$name" ]; then found="$dir/$name"; break; fi
    done
    if [ -z "$found" ]; then
      printf '%s\t%s\n' "$crate" "$part" >> "$work/missing.tsv"
      continue
    fi
    ids="$ids $(keep "$found" "$part" "$crate")"
  done

  # An upstream that ships a NOTICE ships its contents too — Apache-2.0 §4(d), which is the one
  # duty that branch adds over MIT's and the reason ADR-019 §Which branch elects MIT where it can.
  for name in NOTICE.txt NOTICE; do
    if [ -f "$dir/$name" ]; then
      ids="$ids $(keep "$dir/$name" NOTICE "$crate")"
      break
    fi
  done

  printf '%s\t%s\t%s\n' "$crate" "$branch" "$(echo $ids)" >> "$work/roster.tsv"
done < "$roster_in"

mkdir -p "$out"
rm -rf "$out/texts" "$out/uses.tsv" "$out/roster.tsv" "$out/missing.tsv"
cp -r "$work/texts" "$out/texts"
cp "$work/uses.tsv" "$work/roster.tsv" "$work/missing.tsv" "$out/"

echo "harvest-notices: $(wc -l < "$work/roster.tsv") crates, $(ls "$work/texts" | wc -l) distinct texts, $(cat "$work"/texts/* | wc -c) bytes, $(wc -l < "$work/missing.tsv") with no text of their own"
