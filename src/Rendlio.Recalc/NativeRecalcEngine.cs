using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Recalc;

/// <summary>
/// FS-11 §4's adapter over <c>rendlio-recalc-shim</c> — the one real
/// <see cref="IRecalcEngine"/>, and the only P/Invoke surface FS-12 §13 admits beside
/// <c>Rendlio.Text</c>'s.
/// </summary>
/// <remarks>
/// <para><b>One instance and one workbook handle per conversion, used from one thread at a
/// time.</b> That is FS-11 §5.1's thread-safety contract restated on this side: the shim's own
/// header says "one engine handle per conversion, and a handle is used from one thread at a time",
/// and nothing here adds a lock to widen it. Two conversions running side by side take two
/// instances, which share no state at all — not even the shim's error slot, which is per engine
/// handle.</para>
/// <para><b>A missing library is never an exception.</b>
/// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> answers
/// <see langword="false"/> with a detail, which FS-11 §2.7 (g) case 1 routes through FS-04's
/// refusal path: the conversion continues and reports that the rules did not run. The ordinary
/// state of a fresh checkout is that no library exists (<c>artifacts/native/</c> is git-ignored),
/// so this is the common path rather than the error path.</para>
/// <para><b>The frozen parameters are frozen at construction</b>, not per call. The shim's
/// <c>create</c> takes the reference instant and binds <c>TODAY()</c>/<c>NOW()</c> to it for the
/// life of the handle (FS-11 §3.5, ADR-019 decision 3 — the engine's <c>system-clock</c> feature is
/// compiled out, so the injected instant is the only clock there is). That is why
/// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> takes
/// <see cref="EvalOptions"/> where FS-11 §4's sketch shows it only on the two evaluating members:
/// an adapter that accepted a different clock per call would have to rebuild the engine and reload
/// the workbook to honour it, and one that accepted it and ignored it would put a second date in
/// front of the engine — the failure §3.5 is written to prevent.
/// <see cref="EvaluateExpressions"/> therefore <em>checks</em> the options it is handed against the
/// ones it was built with rather than re-reading them.</para>
/// <para><b>Buffer ownership.</b> Every <c>RBuf</c> the shim writes is freed through
/// <c>rendlio_recalc_v1_free</c> in a <c>finally</c> (<see cref="ShimAbi.Drain"/>), including the
/// one case FS-11 §5.2 documents where a payload arrives beside a nonzero status. Every buffer
/// Rendlio sends is pinned by the interop generator's own <c>fixed</c> and is never seen by the
/// shim after the call returns.</para>
/// </remarks>
public sealed class NativeRecalcEngine : IRecalcEngine
{
    /// <summary>
    /// The C ABI revision this adapter speaks — the <c>v1</c> in every symbol it imports.
    /// </summary>
    /// <remarks>
    /// A shim reporting anything else exports a different set of symbols (FS-11 §4: "it changes
    /// when the C ABI changes shape, which is a new set of <c>rendlio_recalc_v2_*</c> symbols and
    /// not a silent bump"), so the mismatch is refused at
    /// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> as §2.7 (g) case
    /// 1 rather than discovered as a wrong answer later.
    /// </remarks>
    public const int SupportedAbiVersion = 1;

    /// <summary>
    /// How many cells one <c>evaluate_formatting</c> call carries before the token is observed
    /// again.
    /// </summary>
    /// <remarks>
    /// <para>FS-11 §4's rule is that "all adapter calls honour <c>CancellationToken</c>", and one
    /// ABI call is atomic — there is no callback the shim offers to interrupt it. So the
    /// granularity of cancellation inside this member is the size of the call, and this constant
    /// is that size.</para>
    /// <para>It is <see cref="FormattingEvaluation.BatchSize"/>'s number deliberately: the
    /// in-tree caller already batches at that size, so production never splits a batch and pays
    /// nothing for this, while a host that hands the member a whole sheet's worth of cells still
    /// gets a bounded cancellation latency instead of one uninterruptible call.</para>
    /// </remarks>
    public const int CellsPerAbiCall = FormattingEvaluation.BatchSize;

    /// <summary>
    /// What <see cref="SupportedFunctions"/> puts in <see cref="RecalcProfile.ProfileVersion"/>:
    /// the document it builds is the engine's live registry rather than a published, versioned
    /// promise, and the slot names that instead of carrying a number no document was issued under.
    /// </summary>
    private const string RuntimeRegistryVersion = "runtime";

    private readonly ShimEngineHandle _engine;
    private readonly EvalOptions _options;
    private readonly RecalcProfile _supported;

    private bool _disposed;

    private NativeRecalcEngine(
        ShimEngineHandle engine,
        EvalOptions options,
        EngineInfo info,
        RecalcProfile supported)
    {
        _engine = engine;
        _options = options;
        Info = info;
        _supported = supported;
    }

    /// <inheritdoc/>
    public EngineInfo Info { get; }

    /// <summary>
    /// Loads the shim and creates one engine handle bound to <paramref name="options"/>' frozen
    /// clock — or reports why no engine exists (FS-11 §2.7 (g) case 1).
    /// </summary>
    /// <param name="options">
    /// The run's frozen evaluation parameters (FS-11 §3.5). <see cref="EvalOptions.ReferenceDate"/>
    /// is <b>R</b>, already resolved by FS-04 §5.7's precedence, and is what <c>TODAY()</c> and
    /// <c>NOW()</c> evaluate to for the life of this instance.
    /// </param>
    /// <param name="engine">The engine, or <see langword="null"/>.</param>
    /// <param name="unavailableDetail">
    /// Why no engine exists — the text FS-04's W2502 prints after <c>engine unavailable:</c> — or
    /// <see langword="null"/> when one does.
    /// </param>
    /// <returns><see langword="true"/> when an engine was produced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <remarks>
    /// <b>Never throws for a library that is missing, will not load, answers with the wrong ABI
    /// version, or reports an empty function registry.</b> Those four are FS-11 §2.7 (g) case 1 —
    /// "no engine instance was ever produced" — which the report marks with null identity fields
    /// (§2.7 (h) rule 2) and which costs the run its conditional formatting and nothing else. An
    /// exception here would instead reach <see cref="FormattingEvaluation.Create"/>'s factory as a
    /// failure it has to describe from a stack trace.
    /// </remarks>
    public static bool TryCreate(
        EvalOptions options,
        [NotNullWhen(true)] out NativeRecalcEngine? engine,
        out string? unavailableDetail) =>
        TryCreate(options, AppContext.BaseDirectory, out engine, out unavailableDetail);

    /// <summary>
    /// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> with the probe
    /// root named, so the native test lane can drive the absent case.
    /// </summary>
    /// <param name="options">The run's frozen evaluation parameters.</param>
    /// <param name="probeRoot">
    /// The application base to look under. Production passes
    /// <see cref="AppContext.BaseDirectory"/>; a directory with no library beneath it is FS-11
    /// §2.7 (g) case 1 and is answered with a detail.
    /// </param>
    /// <param name="engine">The engine, or <see langword="null"/>.</param>
    /// <param name="unavailableDetail">Why no engine exists, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when an engine was produced.</returns>
    /// <remarks>
    /// The probe decides only whether to <em>attempt</em>; the load itself is always the resolver's,
    /// against <see cref="AppContext.BaseDirectory"/>, because a <c>NativeLibrary</c>
    /// resolver is installed per assembly and cannot be pointed somewhere else per call. In
    /// production the two are the same directory, which is what makes the probe's answer the load's
    /// answer.
    /// </remarks>
    internal static bool TryCreate(
        EvalOptions options,
        string probeRoot,
        [NotNullWhen(true)] out NativeRecalcEngine? engine,
        out string? unavailableDetail)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(probeRoot);

        engine = null;

        string? installFailure = ShimLibrary.EnsureResolverInstalled();
        if (installFailure is not null)
        {
            unavailableDetail = installFailure;
            return false;
        }

        if (!ShimLibrary.TryResolvePath(probeRoot, out _, out string missing))
        {
            unavailableDetail = missing;
            return false;
        }

        ShimEngineHandle handle = new();
        try
        {
            WireWriter request = new(ShimWire.MagicOptions, 64);
            request.Int64(options.FrozenNow.ToUnixTimeSeconds());
            request.Utf8(options.TimeZoneId);
            request.UInt64((uint)options.RandSeed);

            ReadOnlySpan<byte> blob = request.Written;
            int status = ShimAbi.Create(blob, (nuint)blob.Length, out nint created);
            if (status != ShimAbi.Ok)
            {
                // No handle, so there is no engine error slot to read: the shim records a failed
                // `create` in its thread-local bootstrap slot, which `last_error` only reaches
                // through a NULL engine pointer. A handle-typed import cannot pass one, and
                // inventing an invalid handle to read it would be a null dereference on the far
                // side. The status name is what this case can honestly report.
                unavailableDetail =
                    "rendlio_recalc_v1_create refused the run's frozen options with "
                    + StatusName(status)
                    + "; the reference date was "
                    + options.ReferenceDate.ToString("O", CultureInfo.InvariantCulture)
                    + " in time zone "
                    + options.TimeZoneId;
                return false;
            }

            handle.Adopt(created);

            EngineInfo info = ReadEngineInfo(handle);
            if (info.AbiVersion != SupportedAbiVersion)
            {
                unavailableDetail =
                    "the shim reports C ABI version "
                    + info.AbiVersion.ToString(CultureInfo.InvariantCulture)
                    + " and this build imports rendlio_recalc_v"
                    + SupportedAbiVersion.ToString(CultureInfo.InvariantCulture)
                    + "_* (FS-11 §4); rebuild it with `"
                    + ShimLibrary.BuildCommand
                    + "`";
                return false;
            }

            // FS-11 §4's "queried once at startup and cached", read literally: startup is HERE,
            // and the alternative — reading it at the first call — is what let an empty registry
            // become an engine's permanent answer (RE-1184). Reading it at creation costs one ABI
            // call and buys two things the lazy form could not. An engine that reports NO
            // functions is refused as §2.7 (g) case 1, with a detail, rather than produced and
            // asked later; and the refusal is order-independent, because an engine is necessarily
            // created before any workbook is loaded through it, so the cold path is the only path
            // this call ever takes.
            RecalcProfile supported = ReadRegistry(handle, info);

            engine = new NativeRecalcEngine(handle, options, info, supported);
            handle = null!;
            unavailableDetail = null;
            return true;
        }
        catch (Exception failure) when (IsLoadFailure(failure))
        {
            // The library resolved as a file and still would not load or would not export what
            // this build imports: a truncated artefact, the wrong architecture, a shim built from
            // sources that do not carry these symbols. All three are §2.7 (g) case 1 — no engine
            // instance was ever produced — and none of them is this adapter's caller's to handle.
            unavailableDetail = LoadFailureDetail(failure);
            return false;
        }
        catch (RecalcEngineException failure)
        {
            // A handle that exists and cannot answer for itself. FS-11 §2.7 (h) rule 2 makes the
            // null identity fields mean "no handle was ever produced", and an engine whose
            // `engine_info` faults is the nearest honest thing to that. The registry read that
            // follows it arrives here too, including the one case the shim answers OK for — an
            // empty registry, which is an engine that can evaluate nothing.
            unavailableDetail = failure.Message;
            return false;
        }
        finally
        {
            handle?.Dispose();
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para><b>The engine's registry, not Rendlio's promise.</b> The shim enumerates every
    /// function the engine has registered (FS-11 §4: "the runtime source of truth that CI asserts
    /// is a superset of <c>spec/recalc-profile-v1.yaml</c>"), so the document this builds carries
    /// names and nothing else — no argument forms, no certification, no excluded-by-design list.
    /// Those are the <em>published</em> profile's, and
    /// <see cref="RecalcProfile.FunctionsMissingFrom"/> — the one member that reads this result —
    /// reads names alone.</para>
    /// <para><b>Both scopes carry the same list</b>, because the engine's registry is not
    /// partitioned by scope: a function is registered or it is not, and which scope may use it is
    /// the published document's ruling. Populating only one would make the superset assertion
    /// vacuous for the other.</para>
    /// <para><b>Read at construction, not here</b>, which is §4's rule taken literally ("queried
    /// once at startup and cached") and is what makes this member total: every instance that
    /// exists was produced by a
    /// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> that already had
    /// the answer, so there is no ABI call on this path, no fault it can raise, and no window in
    /// which the document does not exist yet.</para>
    /// </remarks>
    public RecalcProfile SupportedFunctions()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _supported;
    }

    /// <summary>
    /// The engine's function registry, as the profile document
    /// <see cref="SupportedFunctions"/> hands out.
    /// </summary>
    /// <param name="engine">The live engine handle.</param>
    /// <param name="info">The identity this document reports as its engine.</param>
    /// <returns>The registry, which is never empty — an empty one throws.</returns>
    /// <exception cref="RecalcEngineException">
    /// The call faulted, or answered with no functions at all.
    /// </exception>
    private static RecalcProfile ReadRegistry(ShimEngineHandle engine, EngineInfo info)
    {
        int status = ShimAbi.SupportedFunctions(engine, out RBuf buffer);
        byte[] payload = ShimAbi.Drain(ref buffer);
        if (status != ShimAbi.Ok)
        {
            throw Fault(status, "rendlio_recalc_v1_supported_functions", engine);
        }

        return RegistryFrom(payload, info);
    }

    /// <summary>
    /// The registry payload <c>rendlio_recalc_v1_supported_functions</c> writes, as a profile
    /// document — the parsing half of <see cref="ReadRegistry"/>, separated so the lane can put a
    /// payload in front of it that no live shim produces.
    /// </summary>
    /// <param name="payload">The buffer's bytes: <c>namespace TAB name</c>, one per line, UTF-8.</param>
    /// <param name="info">The identity this document reports as its engine.</param>
    /// <returns>The registry as a <see cref="RecalcProfile"/>.</returns>
    /// <exception cref="RecalcEngineException">
    /// The payload names no function. <b>An empty registry is not a legal answer</b> under FS-11
    /// §4: the member is the runtime source of truth CI asserts the published profile against, and
    /// an engine with nothing in it would satisfy that superset rule vacuously while refusing
    /// every rule §2.7 (c)'s preflight put in front of it — reporting the engine as available
    /// throughout. The shim answers <c>OK</c> for it (the registry is process-global and was, until
    /// RE-1184, built only by the first workbook load), so nothing below this line could tell the
    /// two apart, and the caller that would have cached it is
    /// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> — which turns
    /// this into FS-11 §2.7 (g) case 1's detail instead.
    /// </exception>
    internal static RecalcProfile RegistryFrom(byte[] payload, EngineInfo info)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(info);

        List<ProfileFunction> functions = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string line in Encoding.UTF8.GetString(payload).Split('\n'))
        {
            // `namespace<TAB>name`, sorted and deduplicated by the shim. The namespace is dropped
            // rather than folded into the name: the profile spells a function the way ECMA-376 and
            // Excel's own UI do, with no qualifier, and a name that two namespaces both register is
            // one name to a superset check.
            int tab = line.IndexOf('\t', StringComparison.Ordinal);
            string name = (tab >= 0 ? line[(tab + 1)..] : line).Trim();
            if (name.Length > 0 && seen.Add(name))
            {
                functions.Add(new ProfileFunction(name, [], string.Empty, string.Empty));
            }
        }

        if (functions.Count == 0)
        {
            // No status, because the shim reported none: this is the one fault in this file raised
            // on Rendlio's side of the boundary, which is exactly what RecalcEngineException.NoStatus
            // is for.
            throw new RecalcEngineException(
                "rendlio_recalc_v1_supported_functions answered with an empty registry — "
                + info.Name + " " + info.Version
                + " reports no functions at all, so every conditional-formatting rule would be "
                + "refused as unsupported while the engine reported itself available (FS-11 §4); "
                + "rebuild the shim with `" + ShimLibrary.BuildCommand + "`");
        }

        Dictionary<string, IReadOnlyList<ProfileFunction>> scopes = new(StringComparer.Ordinal)
        {
            [RecalcProfile.FormattingScope] = functions,
            [RecalcProfile.StrictV1Scope] = functions,
        };

        return new RecalcProfile(
            RecalcProfile.SchemaId,

            // NOT a profile version, and it says so rather than borrowing a number. This document
            // is the engine's own registry — the runtime side of §4's superset rule — and the
            // published document is the only thing that carries "1.0 upwards" (§6 rule 3). Filling
            // the slot with the engine's version would read as a profile nobody published, and
            // with the published one as a certification nothing performed; the only reader is
            // RecalcProfile.FunctionsMissingFrom, which reads names.
            RuntimeRegistryVersion,
            info.Name,
            info.Version,
            RecalcProfile.ReferenceDateClockBinding,
            scopes,
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal),
            []);
    }

    /// <inheritdoc/>
    public IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(model);
        cancellationToken.ThrowIfCancellationRequested();

        if (model.DateSystem != _options.DateSystem)
        {
            // FS-11 §4 rule 3 makes EvalOptions.DateSystem "the workbook's date system", and the
            // shim reads the system off THIS blob while TODAY() is bound to the instant `create`
            // froze. FS-01 §4.4's two epochs are 1,462 days apart, so a disagreement here is a
            // reference date that compares against a day just over four years away — with nothing
            // in the answer to show for it. FormattingEvaluation.Create makes the same check for
            // the same reason; this is the one an embedder reaches directly.
            throw new ArgumentException(
                "The model declares the "
                + model.DateSystem
                + " date system and this engine was created for "
                + _options.DateSystem
                + ". FS-01 §4.4's two epochs are 1,462 days apart, so the serial TODAY() answers "
                + "with would be compared against a date just over four years away. Build the "
                + "options with EvalOptions.For(referenceDate, model.DateSystem, limits).",
                nameof(model));
        }

        WireWriter request = WorkbookSnapshot(model);
        ReadOnlySpan<byte> blob = request.Written;

        ShimWorkbookHandle handle = new();
        int status = ShimAbi.LoadWorkbook(_engine, blob, (nuint)blob.Length, out nint loaded);
        if (status != ShimAbi.Ok)
        {
            throw Fault(status, "rendlio_recalc_v1_load_workbook");
        }

        handle.Adopt(loaded);
        return new NativeWorkbook(this, handle, model.Sheets.Count);
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always — see the remarks.</exception>
    /// <remarks>
    /// Strict-v1's, and the shim exports no <c>rendlio_recalc_v1_parse</c>. FS-11 §5.2 lists the
    /// symbol and ADR-019 §OPEN-E's third reason records that it is deliberately not exported yet:
    /// its unit is a print closure, which §2.7 substitutes nothing from. The member is declared
    /// because §4 rule 5 requires every member of any engine behind the shim; what it cannot do, it
    /// says rather than approximates.
    /// </remarks>
    public ParsedFormula ParseFormula(
        IWorkbookHandle workbook,
        int sheetIndex,
        CellRef cell,
        string formulaText) =>
        throw StrictV1NotExported(nameof(ParseFormula), "rendlio_recalc_v1_parse");

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always — see <see cref="ParseFormula"/>.</exception>
    public IReadOnlyList<DependencyRef> GetDependencies(IWorkbookHandle workbook, ParsedFormula formula) =>
        throw StrictV1NotExported(nameof(GetDependencies), "rendlio_recalc_v1_dependencies");

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always — see <see cref="ParseFormula"/>.</exception>
    public EvaluationResult EvaluateClosure(
        IWorkbookHandle workbook,
        IReadOnlySet<CellRef> closure,
        EvalOptions options,
        CancellationToken cancellationToken) =>
        throw StrictV1NotExported(nameof(EvaluateClosure), "rendlio_recalc_v1_evaluate");

    /// <inheritdoc/>
    public PreparedExpression PrepareExpression(
        IWorkbookHandle workbook,
        int sheetIndex,
        CellRef origin,
        string formulaText)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(formulaText);
        ArgumentOutOfRangeException.ThrowIfNegative(sheetIndex);

        NativeWorkbook handle = Mine(workbook, nameof(workbook));

        // Range-checked here as well as by the caller, because the shim's own answer for a sheet
        // index it does not have is a WIRE fault — FS-11 §2.7 (g) case 2, which refuses the rule and
        // reports "the request names a sheet the workbook does not have". That is the right shape
        // for a corrupt blob and the wrong one for a caller's off-by-one, which is an argument
        // error and has a name for it.
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sheetIndex, handle.SheetCount);

        WireWriter request = new(ShimWire.MagicFormatting, 64 + (formulaText.Length * 2));
        request.UInt32((uint)sheetIndex);
        request.UInt32((uint)origin.Row1);
        request.UInt32((uint)origin.Col1);
        request.UInt8(ShimWire.ExpressionText);
        request.Utf8(AsFormula(formulaText));
        request.UInt32(0);

        ReadOnlySpan<byte> blob = request.Written;
        int status = ShimAbi.EvaluateFormatting(handle.Handle, blob, (nuint)blob.Length, out RBuf buffer);

        // The analysis form answers with a payload WHATEVER its status — FS-11 §5.2: "the status
        // says THAT the rule is refused, the payload says every reason it is". So the buffer is
        // drained before the status is read, and freed either way.
        byte[] payload = ShimAbi.Drain(ref buffer);

        if (status is not (ShimAbi.Ok or ShimAbi.ErrRefused or ShimAbi.ErrLimit))
        {
            throw Fault(status, "rendlio_recalc_v1_evaluate_formatting (analysis form)");
        }

        Analysis analysis = ReadAnalysis(payload);

        if (status == ShimAbi.Ok)
        {
            return new PreparedExpression(
                analysis.Functions,
                analysis.UnresolvedNames,
                analysis.Extent,
                HasExternalRef: (analysis.Flags & ShimWire.FlagExternalReference) != 0,
                IsArrayFormula: (analysis.Flags & ShimWire.FlagArrayLiteral) != 0,
                HasStructuredRef: (analysis.Flags & ShimWire.FlagStructuredReference) != 0,
                Refusal: null,
                new PreparedToken(handle, analysis.Id, sheetIndex, origin));
        }

        return PreparedExpression.Refused(Refusal(status, analysis));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para><b>Three of <see cref="EvalOptions"/>' seven members are checked here and two are
    /// deliberately not.</b> <see cref="EvalOptions.FrozenNow"/>,
    /// <see cref="EvalOptions.ReferenceDate"/>, <see cref="EvalOptions.TimeZoneId"/> and
    /// <see cref="EvalOptions.DateSystem"/> were consumed at <c>create</c> and
    /// <c>load_workbook</c>, so a second value for any of them would be read by nothing — hence the
    /// refusal. <see cref="EvalOptions.RandSeed"/> travels with them and is fixed at
    /// <see cref="EvalOptions.FrozenRandSeed"/>.</para>
    /// <para><b><see cref="EvalOptions.MaxEvalMs"/> and <see cref="EvalOptions.MaxEvalCells"/> are
    /// not this adapter's to enforce and are not on this ABI.</b> FS-11 §5.2's request carries an
    /// expression, an anchor and a cell list, and the options blob carries an instant, a time zone
    /// and a seed — there is no budget field to fill. Both budgets are the <em>caller's</em> and
    /// are already enforced above this line: FS-11 §2.7 (f) meters the cell budget as
    /// <see cref="FormattingEvaluation.Evaluate"/> issues each batch ("no batch is ever issued
    /// larger than the budget's remainder"), and the wall clock is the FS-12 §6 governor's
    /// checkpoint between batches. An adapter that enforced the deadline itself would have to read
    /// a clock, which FS-00 §3 R4 and RENDLIO002 forbid in engine code — so the two members are
    /// passed on this record and consumed above rather than here, and a caller that changes either
    /// between batches is not contradicting anything this engine holds.</para>
    /// </remarks>
    public IReadOnlyList<EngineValue> EvaluateExpressions(
        IWorkbookHandle workbook,
        PreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        EvalOptions options,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(options);

        NativeWorkbook handle = Mine(workbook, nameof(workbook));
        PreparedToken token = Token(expression, handle);

        if (options.FrozenNow != _options.FrozenNow
            || options.DateSystem != _options.DateSystem
            || !string.Equals(options.TimeZoneId, _options.TimeZoneId, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The frozen parameters handed in are not the ones this engine was created with. "
                + "FS-11 §3.5 binds TODAY() and NOW() at rendlio_recalc_v1_create and the workbook's "
                + "date system at rendlio_recalc_v1_load_workbook, so a second set here would be "
                + "read by nothing and would put a date on the page that no call ever used. This "
                + "engine holds "
                + _options.ReferenceDate.ToString("O", CultureInfo.InvariantCulture)
                + " / "
                + _options.DateSystem
                + " and was handed "
                + options.ReferenceDate.ToString("O", CultureInfo.InvariantCulture)
                + " / "
                + options.DateSystem
                + ".",
                nameof(options));
        }

        List<EngineValue> values = new(cells.Count);
        int at = 0;
        while (at < cells.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int count = Math.Min(CellsPerAbiCall, cells.Count - at);
            WireWriter request = new(ShimWire.MagicFormatting, 32 + (count * 8));
            request.UInt32((uint)token.SheetIndex);
            request.UInt32((uint)token.Origin.Row1);
            request.UInt32((uint)token.Origin.Col1);
            request.UInt8(ShimWire.ExpressionPrepared);
            request.UInt32(token.Id);
            request.UInt32((uint)count);
            for (int i = 0; i < count; i++)
            {
                CellRef cell = cells[at + i];
                request.UInt32((uint)cell.Row1);
                request.UInt32((uint)cell.Col1);
            }

            ReadOnlySpan<byte> blob = request.Written;
            int status = ShimAbi.EvaluateFormatting(handle.Handle, blob, (nuint)blob.Length, out RBuf buffer);
            byte[] payload = ShimAbi.Drain(ref buffer);

            if (status != ShimAbi.Ok)
            {
                // Every nonzero status out of the EVALUATING form is a fault, including the two
                // that are refusals out of the analysis form: a refused expression is never
                // evaluated (FS-11 §4 rule 2 takes "a refusal-free result of PrepareExpression"),
                // so ERR_REFUSED here means the shim refused something the analysis accepted —
                // an array RESULT, which no parse can see (§2.7 (c) row 4) — and that ends the
                // rule rather than one cell of it. FormattingEvaluation turns this into §2.7 (g)
                // case 2's per-rule refusal and discards every batch already answered.
                throw Fault(status, "rendlio_recalc_v1_evaluate_formatting (evaluating form)");
            }

            ReadValues(payload, count, values);
            at += count;
        }

        return values;
    }

    /// <summary>Releases the engine handle.</summary>
    /// <remarks>
    /// <b>Workbook handles are not released here.</b> Each is its own ABI object with its own
    /// lifetime and its own <c>destroy_wb</c>, and <see cref="FormattingEvaluation.Dispose"/> closes
    /// the workbook before the engine — the order this type expects, and the one that keeps a
    /// workbook from outliving the instance that would have to report its faults.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _engine.Dispose();
    }

    /// <summary>
    /// Sends a request blob the shim's reader must refuse, and reports what it did — the native
    /// test lane's only way to show that a corrupt request is a status rather than a crash.
    /// </summary>
    /// <param name="workbook">A handle from <see cref="LoadWorkbook"/>.</param>
    /// <param name="request">The bytes, deliberately malformed.</param>
    /// <param name="detail">The shim's <c>last_error</c> text.</param>
    /// <returns>The ABI status.</returns>
    /// <remarks>
    /// Internal, and there is no public way to reach it: every public member builds its own request
    /// and none of them can produce one the shim cannot read. What this pins is the shim's
    /// <c>guard</c> — "a panic is caught and becomes <c>ERR_PANIC</c> … because a native library
    /// that unwinds into a .NET frame is undefined behaviour and one that aborts takes the CLI down
    /// with no output, no compat report and none of §3.7's exit codes" — which is exactly the
    /// property a test has to drive from outside the crate to believe.
    /// </remarks>
    internal int SendMalformedFormattingRequest(
        IWorkbookHandle workbook,
        ReadOnlySpan<byte> request,
        out string detail)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        NativeWorkbook handle = Mine(workbook, nameof(workbook));
        int status = ShimAbi.EvaluateFormatting(handle.Handle, request, (nuint)request.Length, out RBuf buffer);
        ShimAbi.Drain(ref buffer);
        detail = ReadLastError();
        return status;
    }

    /// <summary>
    /// One <c>cfRule/formula</c> text, in the form the engine's parser reads as a formula.
    /// </summary>
    /// <param name="formulaText">The expression, verbatim from the file.</param>
    /// <returns>The same expression with a leading <c>=</c>.</returns>
    /// <remarks>
    /// <para><b>MEASURED, and it is a silent wrong answer without this.</b> A <c>cfRule</c>'s
    /// <c>formula</c> element carries the expression with <em>no</em> leading <c>=</c> — that is how
    /// ECMA-376 stores it and what FS-11 §4 means by "verbatim from the file" — and the engine's
    /// parser reads such a text as a <b>string literal</b>. Driven through this adapter against the
    /// real library, <c>WEEKDAY(D$1,2)&gt;5</c> prepared with no refusal, reported <em>no
    /// functions at all</em>, and evaluated to the text <c>"WEEKDAY(D$1,2)&gt;5"</c> — which FS-04
    /// §5.11's result coercion would then read as a rule that matches nothing, with nothing
    /// reported anywhere. The same text with a leading <c>=</c> reported <c>WEEKDAY</c> and
    /// evaluated to a Boolean.</para>
    /// <para><b>This is not Rendlio parsing the formula</b>, which FS-11 §1 constraint 1 forbids:
    /// no grammar is consulted, no token is recognised and no semantic decision is taken. It is the
    /// engine's own convention for telling its parser that a text is a formula rather than a cell
    /// literal, and the shim already applies it in exactly this shape for a defined name's
    /// reference text (<c>parse_reference_text</c>: "if text.starts_with('=') … else
    /// format!(\"={text}\")").</para>
    /// <para><b>What it costs is one length, and it is named rather than hidden.</b> The shim
    /// measures FS-11 §3.2's 8,192-character cap over the text it is handed — its own
    /// <c>each_of_the_three_structural_maxima_is_measured_separately</c> counts the <c>=</c> — so an
    /// expression of exactly 8,192 characters in the file arrives as 8,193 and is refused as a
    /// structural limit where §3.2 would admit it. The direction is the conservative one (a rule is
    /// refused and reported through FS-04's W2502, never painted from a value nothing computed),
    /// and the durable fix is the shim owning the normalisation so that it measures the file's own
    /// text. FS-11 <b>OPEN-20</b> carries the question and the remedy; the crate is another
    /// change's to edit.</para>
    /// </remarks>
    private static string AsFormula(string formulaText) =>
        formulaText.StartsWith('=') ? formulaText : "=" + formulaText;

    /// <summary>FS-11 §5.2's status codes, in the shim's own spelling.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The name and the number.</returns>
    private static string StatusName(int status)
    {
        string name = status switch
        {
            ShimAbi.Ok => "OK",
            ShimAbi.ErrArgument => "ERR_ARGUMENT",
            ShimAbi.ErrWire => "ERR_WIRE",
            ShimAbi.ErrEngine => "ERR_ENGINE",
            ShimAbi.ErrRefused => "ERR_REFUSED",
            ShimAbi.ErrLimit => "ERR_LIMIT",
            ShimAbi.ErrPanic => "ERR_PANIC",
            _ => "an unknown status",
        };

        return name + " (" + status.ToString(CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>Whether a failure is the library failing to load rather than the engine faulting.</summary>
    /// <param name="failure">The exception.</param>
    /// <returns><see langword="true"/> for FS-11 §2.7 (g) case 1's three shapes.</returns>
    private static bool IsLoadFailure(Exception failure) =>
        failure is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    /// <summary>
    /// FS-11 §2.7 (g) case 1's detail for a library that resolved as a file and then would not
    /// load — <b>composed here rather than taken from the exception</b>.
    /// </summary>
    /// <param name="failure">One of <see cref="IsLoadFailure"/>'s three shapes.</param>
    /// <returns>The text FS-04's W2502 prints after <c>engine unavailable:</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="failure"/> is null.</exception>
    /// <remarks>
    /// <para><b>The runtime's own message carries host paths, and this string is published.</b>
    /// <c>Rendlio.Engine</c>'s composition (RE-1460) carries it into the compat report as FS-04
    /// §5.11's <c>{reason}</c>. On Unix a <see cref="DllNotFoundException"/> raised by the default
    /// probing appends <c>dlerror()</c>'s text, every entry of which begins with the absolute path
    /// that was tried, so <c>failure.Message</c> would put
    /// <c>/home/…/librendlio_recalc_shim.so: cannot open shared object file</c> into a
    /// user-facing artefact that FS-10 §7.1 keeps every other path out of, and would make one
    /// file's report differ between two machines against FS-00 §3 R4. Windows' message for the same
    /// exception names no path at all, so the leak is invisible to a Windows-only gate — the
    /// platform class CONTRIBUTING.md's gate section describes.</para>
    /// <para><b>Sanitising was the alternative and is not enough</b>: <c>dlerror()</c> names every
    /// dependency it tried, which includes paths under no directory this assembly knows to strip.
    /// So nothing of the exception's text is carried and the kind alone is named — deterministic,
    /// never localised, and enough to tell the three apart. The same reasoning is already in
    /// <see cref="ShimLibrary.TryResolvePath"/>'s remark for the case where nothing was found at
    /// all; this is the branch that reaches it with a file in hand.</para>
    /// </remarks>
    internal static string LoadFailureDetail(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        string cause = failure switch
        {
            EntryPointNotFoundException =>
                "it loaded and does not export the rendlio_recalc_v1_* entry points this build "
                + "imports (FS-11 §5.2), so it was built from sources that do not carry them",
            BadImageFormatException =>
                "the file is not a library this process can load — a truncated artefact, or one "
                + "built for another architecture",
            _ =>
                "the operating system would not load it or one of its dependencies",
        };

        return "the native formula-engine shim (" + ShimLibrary.FileName() + ") is beside this "
            + "build and could not be used: " + cause + " (" + failure.GetType().Name + "). "
            + "Rebuild it with `" + ShimLibrary.BuildCommand + "`.";
    }

    private static NotSupportedException StrictV1NotExported(string member, string entryPoint) =>
        new(member + " is FS-11 §3's strict-v1 member and " + entryPoint + " is not exported by "
            + "this shim. FS-11 §5.2 lists the symbol and ADR-019 §OPEN-E records the absence as "
            + "deliberate: its unit is a print closure, which the formatting scope substitutes "
            + "nothing from, so it belongs to the M4 --recalculate=strict-v1 programme. Nothing in "
            + "FS-11 §2.7's path calls this member.");

    /// <summary>The engine's identity, read once per handle.</summary>
    /// <param name="engine">The handle.</param>
    /// <returns>FS-11 §4's <c>EngineInfo</c>.</returns>
    private static EngineInfo ReadEngineInfo(ShimEngineHandle engine)
    {
        int status = ShimAbi.EngineInfo(engine, out RBuf buffer);
        byte[] payload = ShimAbi.Drain(ref buffer);
        if (status != ShimAbi.Ok)
        {
            throw new RecalcEngineException(
                status,
                "rendlio_recalc_v1_engine_info returned " + StatusName(status)
                + "; a handle that cannot answer for itself is FS-11 §2.7 (g) case 1");
        }

        WireReader reader = new(payload, "engine identity");
        reader.ExpectMagic(ShimWire.MagicEngineInfo);
        string name = reader.Utf8String();
        string version = reader.Utf8String();
        // Unchecked, deliberately: the only thing this value is read for is the equality test in
        // TryCreate, and a shim reporting a revision no `int` can hold has to land in that refusal
        // — FS-11 §2.7 (g) case 1, false with a detail — rather than as an OverflowException
        // escaping the one member the FS says never throws for a library it cannot use.
        int abi = unchecked((int)reader.UInt32());
        reader.ExpectEnd();

        return new EngineInfo(name, version, abi);
    }

    /// <summary>The values-only snapshot FS-11 §2.7 (a) and §5.4 describe.</summary>
    /// <param name="model">The model, as FS-01's parse left it.</param>
    /// <returns>The <c>MAGIC_WORKBOOK</c> blob.</returns>
    /// <remarks>
    /// <b>No formula text is ever sent.</b> A formula cell contributes its cached value and nothing
    /// else, which is what makes FS-11 §1 constraint 2 — never mix fresh and stale — hold by
    /// construction: there is no field on this wire for a formula, so nothing downstream can
    /// recalculate one.
    /// </remarks>
    private static WireWriter WorkbookSnapshot(WorkbookModel model)
    {
        WireWriter writer = new(ShimWire.MagicWorkbook, 64 * 1024);
        writer.UInt8(model.DateSystem == DateSystem.Date1904
            ? ShimWire.DateSystem1904
            : ShimWire.DateSystem1900);

        writer.UInt32((uint)model.Sheets.Count);
        foreach (Sheet sheet in model.Sheets)
        {
            WriteSheet(writer, sheet);
        }

        WriteDefinedNames(writer, model);
        return writer;
    }

    private static void WriteSheet(WireWriter writer, Sheet sheet)
    {
        // The planes are written in five runs and the address plane last, so the cell set has to
        // be settled before the first byte of any of them goes down.
        List<(int Row, int Col, byte Kind, double Number, string Text)> cells = [];
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                // FS-01 §4.2: an address outside the addressable range "names no cell in any
                // workbook, whatever the markup says", and the parse has already reported it
                // (W1016). Sending it would ask the engine to model a cell that does not exist.
                if (!cell.Ref.IsAddressable)
                {
                    continue;
                }

                if (TryEncode(sheet, cell, out byte kind, out double number, out string text))
                {
                    cells.Add((cell.Ref.Row1, cell.Ref.Col1, kind, number, text));
                }
            }
        }

        ArrayBufferWriter<byte> pool = new();
        uint[] offsets = new uint[cells.Count + 1];
        for (int i = 0; i < cells.Count; i++)
        {
            offsets[i] = (uint)pool.WrittenCount;
            string text = cells[i].Text;
            if (text.Length > 0)
            {
                int bytes = Encoding.UTF8.GetByteCount(text);
                Encoding.UTF8.GetBytes(text, pool.GetSpan(bytes));
                pool.Advance(bytes);
            }
        }

        offsets[cells.Count] = (uint)pool.WrittenCount;

        writer.Utf8(sheet.Name);
        writer.UInt32((uint)cells.Count);
        foreach ((_, _, byte kind, _, _) in cells)
        {
            writer.UInt8(kind);
        }

        foreach ((_, _, _, double number, _) in cells)
        {
            writer.Double(number);
        }

        foreach (uint offset in offsets)
        {
            writer.UInt32(offset);
        }

        writer.UInt32((uint)pool.WrittenCount);
        writer.Raw(pool.WrittenSpan);

        foreach ((int row, int col, _, _, _) in cells)
        {
            writer.UInt32((uint)row);
            writer.UInt32((uint)col);
        }
    }

    /// <summary>One cell's value on the wire, or <see langword="false"/> for an absent cell.</summary>
    /// <param name="sheet">The sheet, for a fault message.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="kind">The kind byte.</param>
    /// <param name="number">The number plane's word.</param>
    /// <param name="text">The string plane's slice.</param>
    /// <returns><see langword="false"/> when the cell contributes nothing.</returns>
    private static bool TryEncode(Sheet sheet, Cell cell, out byte kind, out double number, out string text)
    {
        number = 0;
        text = string.Empty;

        switch (cell.Value)
        {
            case CellValue.Number value:
                kind = ShimWire.KindNumber;
                number = value.Value;
                return true;

            case CellValue.Text value:
                kind = ShimWire.KindText;
                text = Plain(value.Value);
                return true;

            case CellValue.Boolean value:
                kind = value.Value ? ShimWire.KindBooleanTrue : ShimWire.KindBooleanFalse;
                return true;

            case CellValue.Error value:
                kind = ShimWire.KindError;
                number = ErrorCode(sheet, cell, value.Value);
                return true;

            default:
                // Blank. `KIND_EMPTY` says the same thing on the wire — the shim's decoder reads it
                // as "an empty cell is an absent cell" — so the cell is left out of the snapshot
                // entirely and the blob is that much smaller. FS-11 §2.7 (a): a cell with no cached
                // result contributes Blank, and an absent cell is what Blank means to the engine.
                kind = ShimWire.KindEmpty;
                return false;
        }
    }

    /// <summary>The wire code for a cached error literal.</summary>
    /// <param name="sheet">The sheet, for the fault message.</param>
    /// <param name="cell">The cell, for the fault message.</param>
    /// <param name="error">The literal FS-01 §4.3 decoded.</param>
    /// <returns>The code, which is FS-01 §4.3's own ordinal.</returns>
    /// <exception cref="RecalcEngineException">The engine's value model has no such kind.</exception>
    /// <remarks>
    /// <para><b>Five of FS-01 §4.3's fourteen kinds have no code on this wire</b> —
    /// <c>#GETTING_DATA</c>, <c>#FIELD!</c>, <c>#CONNECT!</c>, <c>#BLOCKED!</c> and
    /// <c>#PYTHON!</c> — because the engine's own error set does not name them
    /// (<c>native/rendlio-recalc-shim/src/wire.rs</c>, the error-code table). The shim refuses an
    /// unknown code as <c>ERR_WIRE</c> "never silently folded into a neighbour", and the fault it
    /// raises there names a number; raising it here instead names the sheet, the cell and the
    /// literal, which is the same outcome with a message a reader can act on.</para>
    /// <para><b>What it costs is every rule, and that is FS-11 <c>OPEN-18</c>'s subject.</b> This is
    /// a <c>load_workbook</c> failure, so §2.7 (g) case 2 refuses every rule with
    /// <c>prepared: 0</c> rather than the rules that read the cell — OPEN-10's fallback ("every
    /// cached error … is passed to the engine as an error value") and §5.2's wire format cannot
    /// both be satisfied for these five. Reporting the refusal is the only reading that is not a
    /// silent substitution, which is the direction FS-00 §15 rule 2 settles on.</para>
    /// </remarks>
    private static double ErrorCode(Sheet sheet, Cell cell, CellError error) => error switch
    {
        CellError.Null or CellError.Div0 or CellError.Value or CellError.Ref or CellError.Name
            or CellError.Num or CellError.NA or CellError.Spill or CellError.Calc => (double)error,
        _ => throw new RecalcEngineException(
            "the cached value at " + sheet.Name + "!" + cell.Ref.ToA1() + " is " + error
            + ", which FS-01 §4.3 names and the engine's value model does not (FS-11 §5.2's wire "
            + "format carries nine of the fourteen). FS-11 OPEN-18 holds the question of what a "
            + "workbook carrying one should cost; until it is measured this is a load fault, so "
            + "§2.7 (g) case 2 refuses every rule rather than substituting an error the engine "
            + "never computed."),
    };

    private static void WriteDefinedNames(WireWriter writer, WorkbookModel model)
    {
        // Sheet-scoped names index this blob's sheet list, which is the order of model.Sheets;
        // DefinedName.LocalSheetId is a Sheet.Index, which FS-01 OPEN-20 says is a position in
        // workbook.xml's own `sheets` element and need not be the same number. The map is built
        // rather than assumed.
        Dictionary<int, int> byDeclaredIndex = new();
        for (int position = 0; position < model.Sheets.Count; position++)
        {
            byDeclaredIndex[model.Sheets[position].Index] = position;
        }

        List<(DefinedName Name, uint Scope)> names = [];
        foreach (DefinedName name in model.DefinedNames)
        {
            if (name.LocalSheetId is not { } declared)
            {
                names.Add((name, ShimWire.ScopeWorkbook));
                continue;
            }

            // FS-01 §4.6: "an index past the end of the sheet list scopes the name to no sheet".
            // Sending it would be a fatal load fault for the whole workbook ("scopes a sheet the
            // workbook does not have"), where omitting it leaves the name undefined — which is how
            // the shim itself delivers a name it cannot model, and which FS-11 §2.7 (c) row 6 then
            // refuses per rule that reads it rather than per workbook.
            if (byDeclaredIndex.TryGetValue(declared, out int position))
            {
                names.Add((name, (uint)position));
            }
        }

        writer.UInt32((uint)names.Count);
        foreach ((DefinedName name, uint scope) in names)
        {
            writer.Utf8(name.Name);
            writer.UInt32(scope);

            // FS-01 §4.6 parses the text into `Areas` when it is a reference union and leaves them
            // empty otherwise — a constant, a formula, a 3-D or external reference. That is exactly
            // the split the shim's `is_formula` field asks for: what it cannot read as a reference
            // it evaluates once against the frozen clock (ADR-019 decision 4).
            writer.UInt8(name.IsReferenceUnion ? (byte)0 : (byte)1);

            // The same normalisation, and for the same measured reason — see `AsFormula`. A
            // `definedName` element holds its text with no leading `=`, and the shim's
            // formula-valued branch parses it verbatim: `today`, whose text is `TODAY()`,
            // registered as the STRING "TODAY()" and every rule reading it compared a serial
            // against characters and answered false, with no refusal and nothing reported.
            // MEASURED on `spec/fixtures/CF/expression-gantt`, whose today rule then painted no
            // cell where Excel's own saved helper block says it paints twelve. The reference-union
            // branch is unaffected: the shim's `parse_reference_text` prepends the same character
            // when it is missing, so a text that already carries one is left alone.
            writer.Utf8(AsFormula(name.Text));
        }
    }

    private static string Plain(RichText text)
    {
        if (text.Runs.Count == 1)
        {
            return text.Runs[0].Text;
        }

        StringBuilder builder = new();
        foreach (RichRun run in text.Runs)
        {
            builder.Append(run.Text);
        }

        return builder.ToString();
    }

    /// <summary>The analysis form's payload, decoded.</summary>
    /// <param name="payload">The <c>MAGIC_PREPARED</c> bytes.</param>
    /// <returns>Every fact one parse produced.</returns>
    private static Analysis ReadAnalysis(byte[] payload)
    {
        WireReader reader = new(payload, "expression analysis");
        reader.ExpectMagic(ShimWire.MagicPrepared);
        uint id = reader.UInt32();
        uint flags = reader.UInt32();
        uint limits = reader.UInt32();
        uint parseStatus = reader.UInt32();
        uint length = reader.UInt32();
        uint depth = reader.UInt32();
        uint maxArgs = reader.UInt32();
        RelativeExtent extent = new(reader.Int32(), reader.Int32(), reader.Int32(), reader.Int32());
        string[] functions = ReadStrings(ref reader);
        string[] excluded = ReadStrings(ref reader);
        string[] unresolved = ReadStrings(ref reader);
        reader.ExpectEnd();

        return new Analysis(id, flags, limits, parseStatus, length, depth, maxArgs, extent, functions, excluded, unresolved);
    }

    private static string[] ReadStrings(ref WireReader reader)
    {
        // Bounded, not checked: a count the buffer cannot back is a fault of the reader's own type
        // rather than an OverflowException, and it is refused before it sizes this array.
        string[] values = new string[reader.Bounded()];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = reader.Utf8String();
        }

        return values;
    }

    /// <summary>The evaluating form's value plane, decoded into <paramref name="into"/>.</summary>
    /// <param name="payload">The <c>MAGIC_VALUES</c> bytes.</param>
    /// <param name="expected">How many cells were asked for.</param>
    /// <param name="into">The list the values are appended to, in request order.</param>
    private static void ReadValues(byte[] payload, int expected, List<EngineValue> into)
    {
        WireReader reader = new(payload, "evaluated values");
        reader.ExpectMagic(ShimWire.MagicValues);
        int count = reader.Bounded();
        int poolLength = reader.Bounded();

        if (count != expected)
        {
            throw new RecalcEngineException(
                "the shim answered " + count.ToString(CultureInfo.InvariantCulture) + " of "
                + expected.ToString(CultureInfo.InvariantCulture) + " cells; FS-11 §4 rule 2 makes "
                + "the results positional and exactly one per requested cell");
        }

        byte[] kinds = reader.Bytes(count).ToArray();
        double[] numbers = new double[count];
        for (int i = 0; i < count; i++)
        {
            numbers[i] = reader.Double();
        }

        int[] offsets = new int[count + 1];
        for (int i = 0; i <= count; i++)
        {
            // Read before the pool is taken, so a valid offset is never larger than what remains.
            // `Slice` still holds each one to the pool's own bounds; this is the conversion.
            offsets[i] = reader.Bounded();
        }

        ReadOnlySpan<byte> pool = reader.Bytes(poolLength);
        reader.ExpectEnd();

        for (int i = 0; i < count; i++)
        {
            into.Add(Value(kinds[i], numbers[i], Slice(pool, offsets, i)));
        }
    }

    private static string Slice(ReadOnlySpan<byte> pool, int[] offsets, int index)
    {
        int start = offsets[index];
        int end = offsets[index + 1];
        if (start < 0 || end < start || end > pool.Length)
        {
            throw new RecalcEngineException(
                "the shim's value plane puts cell "
                + index.ToString(CultureInfo.InvariantCulture)
                + "'s text outside its own string pool");
        }

        return Encoding.UTF8.GetString(pool[start..end]);
    }

    /// <summary>One decoded cell — FS-11 §4's <c>EngineValue</c>.</summary>
    /// <param name="kind">The kind byte.</param>
    /// <param name="number">The number plane's word.</param>
    /// <param name="text">The string plane's slice.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// <b>An error kind FS-01 §4.3 does not name is a fault, not a substitution.</b> The shim
    /// encodes the engine's four extra kinds as <c>ERR_OTHER</c> (255) with the error's own text
    /// beside it, "so the managed side can decide what to do with it" — and
    /// <see cref="EngineValue"/> refuses <see cref="CellError.Unknown"/> at construction precisely
    /// so that the failure lands "where the shim builds the value rather than where
    /// <c>ToCellValue</c> reads it". This is that place. The decision is the one FS-04 §5.1 forces:
    /// spelling it as some neighbouring literal would make a rule match or not match on a value the
    /// engine never computed.
    /// </remarks>
    private static EngineValue Value(byte kind, double number, string text) => kind switch
    {
        ShimWire.KindNumber => EngineValue.OfNumber(number),
        ShimWire.KindText => EngineValue.OfText(text),
        ShimWire.KindBooleanTrue => EngineValue.OfBoolean(true),
        ShimWire.KindBooleanFalse => EngineValue.OfBoolean(false),
        ShimWire.KindEmpty => EngineValue.Empty,
        ShimWire.KindError => EngineValue.OfError(ErrorKind(number, text)),
        _ => throw new RecalcEngineException(
            "the shim's value plane carries kind "
            + kind.ToString(CultureInfo.InvariantCulture)
            + ", which FS-11 §5.2's format does not define"),
    };

    private static CellError ErrorKind(double code, string literal) => code switch
    {
        0 => CellError.Null,
        1 => CellError.Div0,
        2 => CellError.Value,
        3 => CellError.Ref,
        4 => CellError.Name,
        5 => CellError.Num,
        6 => CellError.NA,
        8 => CellError.Spill,
        9 => CellError.Calc,
        _ => throw new RecalcEngineException(
            "the engine produced the error " + (literal.Length > 0 ? literal : "(no literal)")
            + " (wire code " + code.ToString(CultureInfo.InvariantCulture) + "), which FS-01 §4.3 "
            + "does not name — the engine's own set has four kinds outside §4.3's fourteen and the "
            + "shim encodes them as ERR_OTHER. FS-11 §2.7 (g) case 2 refuses the rule; naming one "
            + "of §4.3's literals in its place would decide FS-04 §5.1's comparison on a value "
            + "nothing computed."),
    };

    /// <summary>
    /// Which of FS-11 §2.7 (c)'s causes the shim reported — §4 rule 1's populated
    /// <see cref="ExpressionRefusal"/>, read out of the analysis payload.
    /// </summary>
    /// <param name="status">The call's status: <c>ERR_REFUSED</c> or <c>ERR_LIMIT</c>.</param>
    /// <param name="analysis">The payload beside it.</param>
    /// <returns>The refusal, with the offending identifier in <c>Subject</c> where the shim named one.</returns>
    /// <remarks>
    /// <para><b>The status separates row 8 from the rest</b>, which is FS-11 §5.2's own split:
    /// "<c>ERR_REFUSED</c> rows 3 to 7 (external reference, array formula, structured reference,
    /// unresolvable name, parser rejection), <c>ERR_LIMIT</c> row 8's three maxima". Within
    /// <c>ERR_REFUSED</c> the payload is read in the order §4 lists the kinds, which is the order
    /// the shim's own entry point documents.</para>
    /// <para><b>The excluded-by-design arm is last and is <em>not</em> one of the six.</b> §2.7 (c)
    /// rows 1 and 2 are Rendlio's to decide (§4 rule 4) and
    /// <see cref="FormattingEvaluation.Prepare"/> decides them from the returned function list —
    /// but a shim that detects one anyway "returns <c>ERR_REFUSED</c> naming the function"
    /// (§5.2), and this shim does: <c>EXCLUDED</c> is FS-11 §3.4's list, held to it by the crate's
    /// own test. So the kind is <see cref="ExpressionRefusalKind.ExcludedByDesign"/> rather than
    /// <see cref="ExpressionRefusalKind.OutsideProfile"/>, which is FS-11 <b>OPEN-16</b>'s
    /// implemented ruling — §3.4 is checked before the scope, because a §3.4 function can never be
    /// added to profile v1.x and reporting it as merely uncertified would publish a cause implying
    /// a certification could fix it.</para>
    /// <para>A refusal whose payload names no cause at all is an
    /// <see cref="ExpressionRefusalKind.EngineFault"/> carrying <c>last_error</c>: the rule is
    /// refused either way and inventing a cause would put a reason in the report that nothing
    /// measured.</para>
    /// </remarks>
    private ExpressionRefusal Refusal(int status, Analysis analysis)
    {
        string detail = ReadLastError();

        if (status == ShimAbi.ErrLimit)
        {
            return new ExpressionRefusal(ExpressionRefusalKind.StructuralLimit, string.Empty, detail);
        }

        if (analysis.ParseStatus == ShimWire.ParseRejected)
        {
            return new ExpressionRefusal(ExpressionRefusalKind.ParserRejected, string.Empty, detail);
        }

        if ((analysis.Flags & ShimWire.FlagUnresolvedName) != 0)
        {
            return new ExpressionRefusal(
                ExpressionRefusalKind.UnresolvableName,
                analysis.UnresolvedNames.Count > 0 ? analysis.UnresolvedNames[0] : string.Empty,
                detail);
        }

        if ((analysis.Flags & ShimWire.FlagExternalReference) != 0)
        {
            return new ExpressionRefusal(ExpressionRefusalKind.ExternalReference, string.Empty, detail);
        }

        if ((analysis.Flags & ShimWire.FlagArrayLiteral) != 0)
        {
            return new ExpressionRefusal(ExpressionRefusalKind.ArrayFormula, string.Empty, detail);
        }

        if ((analysis.Flags & ShimWire.FlagStructuredReference) != 0)
        {
            return new ExpressionRefusal(ExpressionRefusalKind.StructuredReference, string.Empty, detail);
        }

        if (analysis.Excluded.Count > 0)
        {
            return new ExpressionRefusal(
                ExpressionRefusalKind.ExcludedByDesign,
                analysis.Excluded[0],
                detail);
        }

        return new ExpressionRefusal(
            ExpressionRefusalKind.EngineFault,
            string.Empty,
            "the shim refused the expression with " + StatusName(status)
            + " and its analysis names no cause"
            + (detail.Length > 0 ? ": " + detail : string.Empty));
    }

    /// <summary>The exception a nonzero status from one of this ABI's calls raises.</summary>
    /// <param name="status">The status the call returned.</param>
    /// <param name="call">The export that returned it.</param>
    /// <returns>The fault, carrying the shim's own message when it recorded one.</returns>
    private RecalcEngineException Fault(int status, string call) => Fault(status, call, _engine);

    /// <summary>The same fault, before an instance exists to read the error slot through.</summary>
    /// <param name="status">The status the call returned.</param>
    /// <param name="call">The export that returned it.</param>
    /// <param name="engine">The handle whose error slot to read.</param>
    /// <returns>The fault, carrying the shim's own message when it recorded one.</returns>
    /// <remarks>
    /// The static form exists for the reason <see cref="ReadLastError(ShimEngineHandle)"/> has
    /// one: <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> reads the
    /// identity and the registry off a handle it has not wrapped in an instance yet, and a fault
    /// there is the same fault with the same detail. One body rather than two, so the startup
    /// path's message cannot drift from every later call's.
    /// </remarks>
    private static RecalcEngineException Fault(int status, string call, ShimEngineHandle engine)
    {
        string detail = ReadLastError(engine);
        return new RecalcEngineException(
            status,
            call + " returned " + StatusName(status) + (detail.Length > 0 ? ": " + detail : string.Empty));
    }

    /// <summary>The shim's message behind the last nonzero status.</summary>
    /// <returns>The text, or the empty string when the shim recorded none.</returns>
    /// <remarks>
    /// Read through the ENGINE handle, which is the only one FS-11 §5.2's <c>last_error</c>
    /// signature takes — and which is why it reaches a fault raised inside a workbook call: the
    /// shim shares one error slot between an engine and every workbook it loaded.
    /// </remarks>
    private string ReadLastError() => ReadLastError(_engine);

    /// <summary>The shim's message behind the last nonzero status, before an instance exists.</summary>
    /// <param name="engine">The handle whose error slot to read.</param>
    /// <returns>The text, or the empty string when the shim recorded none.</returns>
    /// <remarks>
    /// The static form is what the startup path uses:
    /// <see cref="TryCreate(EvalOptions, out NativeRecalcEngine?, out string?)"/> reads the
    /// identity and the registry off a handle it has not wrapped in an instance yet, and a fault
    /// there is worth the same detail as one raised later.
    /// </remarks>
    private static string ReadLastError(ShimEngineHandle engine)
    {
        int status = ShimAbi.LastError(engine, out RBuf buffer);
        byte[] payload = ShimAbi.Drain(ref buffer);
        return status == ShimAbi.Ok ? Encoding.UTF8.GetString(payload) : string.Empty;
    }

    private NativeWorkbook Mine(IWorkbookHandle workbook, string parameter)
    {
        ArgumentNullException.ThrowIfNull(workbook, parameter);

        if (workbook is not NativeWorkbook mine || !ReferenceEquals(mine.Owner, this))
        {
            throw new ArgumentException(
                "The workbook handle was not produced by this engine's LoadWorkbook. A handle is an "
                + "opaque pointer into one engine's own state (FS-11 §4), so answering for another "
                + "engine's would read whatever that pointer happens to address.",
                parameter);
        }

        ObjectDisposedException.ThrowIf(mine.Handle.IsClosed || mine.Handle.IsInvalid, mine);
        return mine;
    }

    private static PreparedToken Token(PreparedExpression expression, NativeWorkbook workbook)
    {
        if (expression.Refusal is not null)
        {
            throw new ArgumentException(
                "The expression carries a refusal, and FS-11 §4 rule 2 takes a refusal-free result "
                + "of PrepareExpression. A refused rule has no values and FS-04 §5.1 would read one "
                + "as 'this rule does not match this cell'.",
                nameof(expression));
        }

        if (expression.EngineAst is not PreparedToken token || !ReferenceEquals(token.Workbook, workbook))
        {
            throw new ArgumentException(
                "The prepared expression carries another engine's or another workbook's parse. The "
                + "token is an index into ONE workbook handle's prepared table, so the same number "
                + "names a different expression in another workbook and evaluating it would paint "
                + "the wrong cells with no error anywhere.",
                nameof(expression));
        }

        return token;
    }

    /// <summary>Everything one analysis returned — the <c>MAGIC_PREPARED</c> payload's fields.</summary>
    /// <param name="Id">The token the evaluating form re-sends.</param>
    /// <param name="Flags">The dependency flags, <c>wire::FLAG_*</c> OR-ed.</param>
    /// <param name="Limits">The structural-limit flags, <c>wire::LIMIT_*</c> OR-ed.</param>
    /// <param name="ParseStatus">Whether the engine's parser accepted the expression.</param>
    /// <param name="Length">The measured character count.</param>
    /// <param name="Depth">The deepest nesting reached, saturating at the limit plus one.</param>
    /// <param name="MaxArgs">The largest argument count of any call.</param>
    /// <param name="Extent">FS-11 §4's <c>RelativeExtent</c>.</param>
    /// <param name="Functions">Every function identifier the expression calls.</param>
    /// <param name="Excluded">The subset of them on FS-11 §3.4's list.</param>
    /// <param name="UnresolvedNames">Every named range the workbook has no definition for.</param>
    /// <remarks>
    /// <see cref="Length"/>, <see cref="Depth"/> and <see cref="MaxArgs"/> are carried and not read:
    /// the shim already composes them into the <c>ERR_LIMIT</c> message this adapter reports as
    /// <see cref="ExpressionRefusal.Detail"/>, and re-deriving the same sentence from three numbers
    /// would be two spellings of one measurement. They are decoded because the payload has them and
    /// a reader that skipped fields would go out of step with the next one added.
    /// </remarks>
    private sealed record Analysis(
        uint Id,
        uint Flags,
        uint Limits,
        uint ParseStatus,
        uint Length,
        uint Depth,
        uint MaxArgs,
        RelativeExtent Extent,
        IReadOnlyList<string> Functions,
        IReadOnlyList<string> Excluded,
        IReadOnlyList<string> UnresolvedNames);

    /// <summary>
    /// <see cref="PreparedExpression.EngineAst"/> for this shim: the token an analysis returned,
    /// with everything the evaluating form has to re-send beside it.
    /// </summary>
    /// <param name="Workbook">The handle the token indexes into.</param>
    /// <param name="Id">The shim's own index.</param>
    /// <param name="SheetIndex">The sheet the expression was prepared on.</param>
    /// <param name="Origin">The anchor the Δ is measured from (FS-11 §4 rule 2).</param>
    /// <remarks>
    /// The anchor travels with the token because the shim checks it rather than believing it: an
    /// origin is fixed at <c>PrepareExpression</c>, so a request re-anchoring a prepared expression
    /// somewhere else is asking for values the FS does not define.
    /// </remarks>
    private sealed record PreparedToken(NativeWorkbook Workbook, uint Id, int SheetIndex, CellRef Origin);

    /// <summary>One workbook loaded into the engine — FS-11 §4's <see cref="IWorkbookHandle"/>.</summary>
    private sealed class NativeWorkbook : IWorkbookHandle
    {
        internal NativeWorkbook(NativeRecalcEngine owner, ShimWorkbookHandle handle, int sheetCount)
        {
            Owner = owner;
            Handle = handle;
            SheetCount = sheetCount;
        }

        /// <summary>The engine that loaded it; every call naming it must be made against that one.</summary>
        internal NativeRecalcEngine Owner { get; }

        /// <summary>The ABI handle.</summary>
        internal ShimWorkbookHandle Handle { get; }

        /// <summary>How many sheets the snapshot carried, for a caller's own range checks.</summary>
        internal int SheetCount { get; }

        /// <inheritdoc/>
        public void Dispose() => Handle.Dispose();
    }
}
