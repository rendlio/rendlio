# `spec/font-profiles/` — the committed half of FS-13 §2.5's candidate font profiles

The candidate is rendered once per profile and the scoreboard publishes both columns side by side
(URS ENG-22). What lives here is the **record** of each profile; what a run uses is a directory
verified against it. The mechanism — reader, verifier, recorder, font-list hash — is
`tools/font-profiles/`, whose README is the contract.

```
ms-fonts/
  fonts.lock.json      (family, file, sha256) for all 39 files — locked, measured
  README.md
ofl-only/
  fonts.lock.json      (family, file, sha256) for all 32 faces — locked, measured
  sources.lock.json    where each of those 32 files comes from: canonical URL, or archive + member
  manifest.json        provenance for the four OFL texts this repo does vendor
  licenses/*.txt       those four texts
  README.md
```

**No font binary is in this directory, and none ever will be.** `ms-fonts` is Microsoft's stock set
and is never redistributed from here under any circumstance; `ofl-only` is ~51 MB of OFL faces, of
which Noto Sans CJK alone is 39.5 MB, fetched against the lock into a git-ignored
`fonts/<profile>/`. `tools/font-profiles.Tests/CommittedProfilesTests` asserts the absence, so a
face committed here is a red build rather than a surprise in a clone.

**Neither profile's lock may be edited by hand.** Both are written in one canonical form by
`tools/font-profiles record`, and a test holds the committed bytes to what the writer emits — so a
hand-edit that reordered rows or reflowed the indentation is a failure here rather than a diff on
the next recording that is entirely formatting.

**`ms-fonts` was recorded on 2026-12-30**, on the licensed Windows rig (FS-13 §2.1) and nowhere else.
Before that the command refused, because the rig of November had no `Aptos`, one of the six families
this profile requires: a set that is short of a family would substitute for it in every score, and the
substitution would be read as an engine result. Office has downloaded that family since, so the lock is
whole — see `ms-fonts/README.md`. Until somebody binds the fonts on a machine that has them, a run under
the profile is an infrastructure error (`FNT001`, §4.2 exit 2). The rig's own registration is a
different record: FS-13 §2.1's font-list hash is over the machine's font *directory* and stands in
`docs/ops/oracle-rig.md` §1.

**Moving anything here is a procedure, not an edit.** A new face, a re-vendored one, a moved
upstream pin: re-record on the machine that has the bytes, re-run the fetch, and let the tests say
whether the records still agree with each other. `docs/adr/014-ofl-only-font-profile-locked-fetch.md`
records why `ofl-only` is fetched rather than vendored, and the licence check behind every family
in it.
