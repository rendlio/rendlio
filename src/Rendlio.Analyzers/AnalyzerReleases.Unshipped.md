; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------------|----------|------------------------------------------------
RENDLIO001 | Rendlio.Security | Error | BannedApiAnalyzer — FS-12 §13 banned APIs and the DllImport/LibraryImport allowlist
RENDLIO002 | Rendlio.Determinism | Error | NonDeterminismAnalyzer — FS-00 §9's DateTime.Now, System.Random and Guid.NewGuid
RENDLIO003 | Rendlio.Correctness | Error | FeatureIdAnalyzer — FS-00 §9 report feature ids only via the generated Features.* constants
RENDLIO005 | Rendlio.Security | Error | UnguardedXmlAnalyzer — FS-12 §4 single XML entry point
