; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------------|----------|------------------------------------------------
RENDLIO001 | Rendlio.Security | Error | BannedApiAnalyzer — FS-12 §13 banned APIs and the DllImport/LibraryImport allowlist
RENDLIO005 | Rendlio.Security | Error | UnguardedXmlAnalyzer — FS-12 §4 single XML entry point
