namespace Rendlio.Model;

/// <summary>One run of a cell's text (FS-01 §5).</summary>
/// <param name="Text">
/// The run's characters, with <c>xml:space="preserve"</c> honoured and <c>_xHHHH_</c> escapes
/// already decoded (§5).
/// </param>
/// <remarks>
/// §5's <c>RunProperties? Props</c> member is deliberately absent until the rich-text front lands
/// it: the properties record reaches into the resolved-colour and font-scheme types the styles
/// module owns (§6), and a placeholder would be a public shape every consumer compiles against
/// before it is right. Text with no properties is exactly what a plain string is, which is all
/// the readers that exist today produce.
/// </remarks>
public sealed record RichRun(string Text);

/// <summary>A cell's text as a sequence of runs (FS-01 §5). Plain text is one run.</summary>
/// <param name="Runs">The runs, in document order.</param>
public sealed record RichText(IReadOnlyList<RichRun> Runs);
