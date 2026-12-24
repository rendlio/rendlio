# Security Policy

Rendlio Sheets parses hostile file formats for a living. Its threat model and the
hostile-file test suite are specified in `docs/FS/FS-12-security-hostile-files.md`;
this document is about how *you* report what we missed.

## Reporting a vulnerability

Email **security@rendlio.com**. Do not open a public GitHub issue for anything
security-sensitive.

Please include:

- the engine version (`rendlio sheets version`) or commit hash;
- the platform (OS, architecture, container image if applicable);
- reproduction steps — ideally the triggering workbook or a minimised sample;
- the impact you believe it has (crash, hang, memory disclosure, file-system
  access, sandbox escape).

If your report contains a sensitive sample you cannot share by plain email, say
so in your first message and we will arrange an encrypted channel. Plain email
plus an arranged channel is the process; no PGP key is published.

## What you can expect

One person maintains this project, so the times below are aims and not promises.

- An acknowledgement within 72 hours of your report.
- A first assessment, with a severity, within 7 days.
- Coordinated disclosure: we ask for 90 days (negotiable) before public details;
  we credit reporters in the release notes unless you prefer otherwise.
- No legal action against good-faith research performed against your own
  installations and files.

There is no paid bug bounty.

## Supported versions

| Version | Security fixes |
|---|---|
| `main` | Fixes land here first |
| Latest tagged release | Yes — patched releases are cut from here |
| Older releases | No — upgrade to the latest release |

## Scope

**In scope** (this repository):

- The conversion engine, CLI, NuGet packages, and Docker images built from this
  repository.
- Hostile-workbook handling: any input file that causes a crash, hang, memory
  disclosure, path traversal, XXE, or resource-limit bypass. The documented
  contract is that hostile input exits with code `3` (invalid input) or `4`
  (resource limit) — a crash (exit `5`) on hostile input is a security bug, not
  merely a defect.

**Out of scope** (report anyway if in doubt — we route it, but it is tracked and
fixed elsewhere):

- The **rendlio.com website**, which is a separate service and not built from this
  repository.
- The code of the **online playground** under `apps/`. The playground is closed and
  that code is not deployed. The parts of `apps/` the release uses, the Dockerfiles
  of the container image, are in scope.
- Denial of service achieved by deliberately configuring resource limits
  (`RENDLIO_MAX_*`) above the documented defaults on your own machine.
- Reports from automated scanners without a working proof of concept.
