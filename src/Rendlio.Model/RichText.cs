namespace Rendlio.Model;

/// <summary>
/// What one rich-text run overrides on the cell's font (FS-01 §5). <b>Every member is nullable,
/// and null means "inherit from the cell font"</b> — the record is a set of overrides, never a
/// resolved font. A run that states one property of its own inherits none, so the reader fills in
/// every member for it: a toggle the run does not mention is <see langword="false"/> there.
/// </summary>
/// <param name="FontName">
/// <c>rPr/rFont/@val</c>, or the theme typeface <see cref="Scheme"/> selected. §6.4: "a
/// <c>scheme</c> value replaces the typeface with the theme <c>fontScheme</c> major/minor latin
/// typeface at model build", so a run carrying both keeps the scheme's face here and records which
/// scheme it came from in <see cref="Scheme"/>.
/// </param>
/// <param name="SizePt"><c>rPr/sz/@val</c>, in points (FS-00 §6's unit everywhere).</param>
/// <param name="Bold"><c>rPr/b</c>.</param>
/// <param name="Italic"><c>rPr/i</c>.</param>
/// <param name="Underline"><c>rPr/u</c>.</param>
/// <param name="Strike"><c>rPr/strike</c>.</param>
/// <param name="VertAlign"><c>rPr/vertAlign/@val</c>.</param>
/// <param name="Color">
/// <c>rPr/color</c>, already resolved to opaque sRGB through §6.7's ladder — the model never holds
/// an unresolved colour reference.
/// </param>
/// <param name="Scheme">
/// <c>rPr/scheme/@val</c>, kept alongside the typeface it produced. Reporting and the text
/// module's fallback hints need to know a face came from the theme rather than from the file.
/// </param>
/// <remarks>
/// §5's record lists exactly these nine members. §6.4's <c>family</c> and <c>charset</c> are
/// deliberately not among them — they are fallback hints for the <em>font</em> record, and a run
/// that carried them would have nowhere to spend them at M1, where physical font resolution is
/// <c>Rendlio.Text</c>'s (W5xxx codes there).
/// </remarks>
public sealed record RunProperties(
    string? FontName,
    double? SizePt,
    bool? Bold,
    bool? Italic,
    UnderlineKind? Underline,
    bool? Strike,
    VertAlignKind? VertAlign,
    Rgba? Color,
    FontScheme? Scheme)
{
    /// <summary>How <see cref="Color"/> was written.</summary>
    public FontColorKind ColorKind { get; init; }
}

/// <summary>One run of a cell's text (FS-01 §5).</summary>
/// <param name="Text">
/// The run's characters, with <c>xml:space="preserve"</c> honoured and <c>_xHHHH_</c> escapes
/// already decoded (§5).
/// </param>
/// <param name="Props">
/// What the run overrides on the cell's font, or <see langword="null"/> when it overrides nothing:
/// a plain string's single run, and equally a run whose <c>rPr</c> is present but empty, as long as
/// no run before it in the string stated properties of its own (§5).
/// </param>
public sealed record RichRun(string Text, RunProperties? Props);

/// <summary>A cell's text as a sequence of runs (FS-01 §5). Plain text is one run.</summary>
/// <param name="Runs">
/// The runs, in document order. Never empty as the readers produce it: a string with no <c>t</c>
/// and no <c>r</c> at all still yields one empty run, so consumers need no separate "no runs" case.
/// </param>
public sealed record RichText(IReadOnlyList<RichRun> Runs)
{
    /// <summary>The empty string, as §5's "plain text = 1 run".</summary>
    public static RichText Empty { get; } = Plain(string.Empty);

    /// <summary>
    /// Text with no run properties — §5's "a single <c>t</c> child (one run, no properties)", and
    /// what a cached formula string or a substituted blank is.
    /// </summary>
    /// <param name="text">The characters, already decoded.</param>
    /// <returns>One run carrying <paramref name="text"/> and no properties.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static RichText Plain(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new RichText([new RichRun(text, null)]);
    }
}
