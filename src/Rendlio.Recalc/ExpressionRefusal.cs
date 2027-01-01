namespace Rendlio.Recalc;

/// <summary>
/// Which of FS-11 §2.7's causes refused a formatting expression, and who decided it.
/// </summary>
/// <remarks>
/// <para>§2.7 (c)'s nine preflight rows and (g)'s two engine-failure cases have one kind each, and
/// row 1 has a second one: <see cref="UncertifiedForm"/>, a certified function used in a way
/// nothing certifies.</para>
/// <para><b>Six are the engine's</b> (§4 rule 1): it reports them as a populated
/// <see cref="PreparedExpression.Refusal"/> rather than as a fault, because a per-rule refusal is
/// an ordinary outcome of preparing a rule the other rules still run beside. <b>Five are
/// Rendlio's to construct</b> (§4 rule 4): the two that are decided against the published profile,
/// the one decided against the sheet's own bounds, and (g)'s two, which
/// <see cref="IRecalcEngine.PrepareExpression"/> cannot report because in the first it is never
/// called and in the second either the call itself failed or there was no workbook handle to make
/// it against.</para>
/// </remarks>
public enum ExpressionRefusalKind
{
    /// <summary>§2.7 (c) row 7: the engine's parser rejected the formula. Engine-reported.</summary>
    ParserRejected,

    /// <summary>
    /// §2.7 (c) row 6: a defined name that cannot be resolved. Engine-reported. An unresolvable
    /// name refuses every rule that reads it — FS-11 OPEN-11 records that cadence and keeps it.
    /// </summary>
    UnresolvableName,

    /// <summary>§2.7 (c) row 3: the formula reaches an external reference. Engine-reported.</summary>
    ExternalReference,

    /// <summary>§2.7 (c) row 4: an array formula, dynamic or legacy CSE. Engine-reported.</summary>
    ArrayFormula,

    /// <summary>§2.7 (c) row 5: a structured table reference. Engine-reported.</summary>
    StructuredReference,

    /// <summary>
    /// §2.7 (c) row 8: formula text &gt; 8,192 characters, nesting depth &gt; 64, or arguments per
    /// function &gt; 255 — the three maxima §3.2 enforces. Engine-reported, except for the length
    /// half, which <see cref="FormattingEvaluation"/> measures with a linear count of its own
    /// (never with a grammar — §1 constraint 1).
    /// </summary>
    StructuralLimit,

    /// <summary>
    /// §2.7 (c) row 1: a function outside the <c>formatting</c> scope of
    /// <c>spec/recalc-profile-v1.yaml</c>. Rendlio's, because the profile is Rendlio's published
    /// promise and the shim does not read it.
    /// </summary>
    OutsideProfile,

    /// <summary>
    /// §2.7 (c) row 2: a function on FS-11 §3.4's excluded-by-design list — outside the profile
    /// <em>by definition</em> and never addable to profile v1.x. Rendlio's, for the same reason as
    /// <see cref="OutsideProfile"/>. The clock row is <b>not</b> here: FS-11 §2.7 (d) binds
    /// <c>NOW</c> and <c>TODAY</c> to the run's reference date rather than refusing them.
    /// </summary>
    ExcludedByDesign,

    /// <summary>
    /// §2.7 (c) row 9: a re-anchoring that would leave the sheet, in a build whose shim cannot
    /// apply FS-04 §5.1's wrap. Rendlio's, decided from
    /// <see cref="PreparedExpression.RelativeExtent"/> and the rule's <c>sqref</c> — never by the
    /// engine, which answers the same shift with <c>#REF!</c>.
    /// </summary>
    /// <remarks>
    /// Declared and not raised by this module. FS-11 <b>OPEN-12</b>'s documented fallback is that
    /// the shim applies the wrap, and row 9 fires only "in a build whose shim cannot" — so the
    /// producer is the P/Invoke adapter over a shim that reported the limitation, and the rule's
    /// <c>sqref</c> never reaches <see cref="FormattingEvaluation.Prepare"/> at all.
    /// </remarks>
    OutOfSheetReanchor,

    /// <summary>
    /// §2.7 (g) <b>case 1</b>: no engine instance was ever produced — the native library is
    /// missing, fails to load, or fails to initialise. The only case with no
    /// <see cref="EngineInfo"/> to read, which is what (h) rule 2's null identity fields mark.
    /// </summary>
    EngineUnavailable,

    /// <summary>
    /// §2.7 (g) <b>case 2</b>: an engine instance that faulted. A handle exists, so the identity
    /// <em>is</em> known and <em>is</em> reported; what varies is the fault's scope — a
    /// <c>load_workbook</c> fault refuses every rule with <c>prepared: 0</c>, an
    /// <c>evaluate_formatting</c> fault refuses the one rule its call belonged to.
    /// </summary>
    EngineFault,

    /// <summary>
    /// §2.7 (c) row 1 for the form of a call: a certified function with arguments no row of its
    /// certification covers, or a construct no measurement covers at all. The subject says which,
    /// as in <c>function LEN with several cells as argument 1</c>.
    /// </summary>
    UncertifiedForm,
}

/// <summary>
/// One refused formatting expression, with the cause named (FS-11 §4, §2.7 (c)).
/// </summary>
/// <param name="Kind">Which of the eleven causes fired.</param>
/// <param name="Subject">
/// The offending identifier — the function name, the defined name, the external reference, the
/// structured reference. Empty when the cause names nothing (the engine is unavailable, or it
/// faulted).
/// </param>
/// <param name="Detail">
/// What the deciding side has to say beyond the identifier: the load failure, the fault, the
/// parser's message, which structural maximum was passed. Empty when there is nothing to add.
/// </param>
/// <remarks>
/// <para><b>A refusal is never spelled as a cell value.</b> FS-04 §5.1 reads an error operand as
/// <em>this rule does not match this cell</em>, so writing <c>#NAME?</c> into each covered cell
/// would turn a refused rule into one that silently matches nothing — which is the failure this
/// record exists to prevent.</para>
/// <para><b>What it costs is one rule's formatting.</b> Never the conversion and never another
/// rule (§2.7 (c)); FS-04 raises <b>W2502</b> once per rule, at collection, and records one
/// <c>unsupported</c> occurrence. FS-11 mints no W6xxx row of its own for it, deliberately: the
/// refusal is a statement about a conditional-formatting rule that did not run, which is FS-04's
/// subject and already has FS-04's code and cadence.</para>
/// </remarks>
public sealed record ExpressionRefusal(ExpressionRefusalKind Kind, string Subject, string Detail)
{
    /// <summary>
    /// The cause, in the words FS-04's W2502 <c>{reason}</c> hole expects.
    /// </summary>
    /// <remarks>
    /// <para>FS-04 §5.11 publishes the reason list and spells three of the causes verbatim — the
    /// engine being unavailable (<c>engine unavailable: {detail}</c>), a function outside the
    /// scope (<c>function INDIRECT is outside the formatting profile</c>) and an unresolvable name
    /// (<c>defined name 'today' could not be evaluated</c>). Those three are reproduced exactly.
    /// The others state the cause FS-04's own sentence states, in the same voice, because that
    /// sentence enumerates the causes without spelling each one: "a function is on FS-11 §3.4's
    /// excluded-by-design list, the formula reaches an external reference, it is an array formula
    /// or carries a structured reference, …, the engine's parser rejects it, or it breaches one of
    /// FS-11's structural caps."</para>
    /// <para><b>This is the cause half only.</b> FS-04 §5.11 composes the hole: "A cause that
    /// belongs to the rule as a whole — the engine is unavailable — is stated alone, because
    /// naming a construct would suggest the others were fine. A cause that belongs to one formula
    /// among several names that formula first and then the cause." The construct identification is
    /// FS-04's, which holds the rule; <see cref="BelongsToTheWholeRule"/> is what tells it which of
    /// the two shapes to use.</para>
    /// </remarks>
    public string Reason => Kind switch
    {
        ExpressionRefusalKind.EngineUnavailable => WithDetail("engine unavailable"),
        ExpressionRefusalKind.EngineFault => WithDetail("engine fault"),
        ExpressionRefusalKind.OutsideProfile =>
            "function " + Subject + " is outside the formatting profile",
        ExpressionRefusalKind.ExcludedByDesign =>
            "function " + Subject + " is on the excluded-by-design list",
        ExpressionRefusalKind.UncertifiedForm => Subject + " is outside the formatting profile",
        ExpressionRefusalKind.UnresolvableName =>
            "defined name '" + Subject + "' could not be evaluated",
        ExpressionRefusalKind.ExternalReference => WithSubject("the formula reaches an external reference"),
        ExpressionRefusalKind.ArrayFormula => WithSubject("the formula is an array formula"),
        ExpressionRefusalKind.StructuredReference => WithSubject("the formula carries a structured reference"),
        // Without the parser's own words, which quote the formula (FS-09 §5). They stay on Detail.
        ExpressionRefusalKind.ParserRejected => "the engine's parser rejected the formula",
        ExpressionRefusalKind.StructuralLimit => WithDetail("the formula breaches a structural limit"),
        ExpressionRefusalKind.OutOfSheetReanchor => WithDetail("re-anchoring would leave the sheet"),
        _ => throw new ArgumentOutOfRangeException(
            nameof(Kind),
            Kind,
            "FS-11 §2.7 states nine preflight rows and two engine-failure cases, and every one of "
                + "them has a kind. A value outside that set is not a cause this engine can name."),
    };

    /// <summary>
    /// Whether the cause is a fact about the <em>rule</em> rather than about one of its formulas —
    /// FS-04 §5.11's split for composing <c>{reason}</c>.
    /// </summary>
    /// <remarks>
    /// True for (g)'s two cases and nothing else: an engine that never loaded, or that faulted,
    /// took out every formula the rule states, so naming one of them "would suggest the others
    /// were fine". The other nine are decided from one formula's own text, its own functions or
    /// its own relative extent, so FS-04 names that formula first.
    /// </remarks>
    public bool BelongsToTheWholeRule =>
        Kind is ExpressionRefusalKind.EngineUnavailable or ExpressionRefusalKind.EngineFault;

    /// <summary>The cause with <see cref="Detail"/> appended, when there is one to append.</summary>
    private string WithDetail(string head) =>
        string.IsNullOrEmpty(Detail) ? head : head + ": " + Detail;

    /// <summary>The cause with <see cref="Subject"/> named, when the engine named one.</summary>
    private string WithSubject(string head) =>
        string.IsNullOrEmpty(Subject) ? head : head + " (" + Subject + ")";
}
