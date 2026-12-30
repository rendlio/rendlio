# ADR-010 — Withdrawn

**Status:** withdrawn

This number recorded the packages of the online playground's services: storage, telemetry and a test
container. The services are no longer part of this repository, and the last of those packages left with
them on 2026-12-30. The number is kept so that the ADR numbers run without a gap and older citations of
ADR-010 still resolve to a document.

What still holds is recorded where it is enforced: `spec/dependency-policy.json` names the projects that
may resolve the `Microsoft.Extensions.*` packages PDFsharp brings with it (ADR-001 §A.7).
