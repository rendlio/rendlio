namespace Rendlio.Text;

/// <summary>
/// One row of the resolved font table FS-10 §3's <c>rendlio sheets fonts list</c> prints: a face a
/// source offers, which of FS-06 §1's steps offers it, and where it is.
/// </summary>
/// <remarks>
/// <para>
/// Produced by <see cref="FontResolver.Inventory"/>, which walks the same memoised scans a
/// conversion resolves over — so this is a view of FS-06 §1's sources and not a second reading of
/// them. It describes a <em>face</em>, not a resolution: nothing here says which face a given
/// <see cref="FontKey"/> would reach, because that is <see cref="FontResolver.Resolve"/>'s answer
/// and it depends on the request.
/// </para>
/// <para>
/// The FS-06 §3 metric-substitution mapping FS-10 §3 also asks for is not on this type. §3's table
/// maps a <em>requested</em> family onto a substitute and names no face at all, so it is a second
/// half of the printed output rather than a column of this one — the CLI reads it from
/// <see cref="MetricSubstitutionTable"/>, which is the table FS-06 §3 publishes.
/// </para>
/// </remarks>
/// <param name="Family">
/// The family the face declares — FS-06 §1's <c>name</c> ID 16, else ID 1, else the file's name.
/// The spelling a workbook would have to ask for to reach it.
/// </param>
/// <param name="Bold">Whether the face declares itself bold (<c>OS/2.fsSelection</c>/<c>head.macStyle</c>).</param>
/// <param name="Italic">Whether the face declares itself italic.</param>
/// <param name="Source">
/// Which FS-06 §1 step offers it: <see cref="FontSource.UserDir"/> (step 1),
/// <see cref="FontSource.System"/> (step 2) or <see cref="FontSource.Bundled"/> (step 3). The
/// three words FS-10 §3 prints — <c>bundled</c>/<c>user</c>/<c>system</c>. The other three
/// <see cref="FontSource"/> values name resolution outcomes rather than sources and never appear
/// here.
/// </param>
/// <param name="Location">
/// Where the face is: the full path for a file in a fonts directory, with the face's number behind it
/// (<c>#2</c>, from 0) when the file is a collection, the manifest resource name
/// for a bundled face, the platform's own handle for a system face. FS-10 §3's <c>path</c> column
/// — bundled faces are embedded resources and have no filesystem path, which is the half of that
/// column FS-10 <b>OPEN-7</b> records.
/// </param>
/// <param name="EmbeddingRestricted">
/// Whether FS-06 §1's fsType gate excludes this face from resolution — <c>OS/2.fsType</c> bit
/// 0x0002 with no installable or editable bit. Listed rather than omitted, because §3 makes this
/// command a support tool and a font missing from the table with no reason given is the answer it
/// must not give. Always false for a bundled face: §1 scopes the gate to steps 1–2 and §2's eight
/// faces are OFL.
/// </param>
public sealed record FontFaceListing(
    string Family,
    bool Bold,
    bool Italic,
    FontSource Source,
    string Location,
    bool EmbeddingRestricted);
