namespace Rendlio.Report;

/// <summary>
/// Marks a parameter that carries a feature id from the generated <see cref="Features"/>
/// constants. Analyzer RENDLIO003 (FS-00 §9) reads this attribute: an argument bound to a
/// <c>[FeatureId]</c> parameter must be a <c>Features.*</c> constant or another
/// <c>[FeatureId]</c> parameter — never a literal, an interpolation, or a local.
/// </summary>
/// <remarks>
/// Hand-written on purpose. It is the analyzer's anchor, so it must exist independently of
/// whatever <c>tools/gen-features</c> emits.
/// </remarks>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class FeatureIdAttribute : Attribute;
