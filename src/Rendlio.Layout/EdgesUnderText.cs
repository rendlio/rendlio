namespace Rendlio.Layout;

/// <summary>
/// The upright edges of one page that a text runs over, or a cell whose borders lean. Excel draws neither a gridline nor a
/// border there (FS-03 §7 and §9.3, measured).
/// </summary>
/// <remarks>
/// An edge is named as <see cref="IEdgeWinners"/> names it, by its row and the column to the right of it. The page's
/// cells are laid out before its lines are drawn, so that both layers of lines can ask.
/// </remarks>
internal sealed class EdgesUnderText
{
    private readonly HashSet<(int Row, int RightColumn)> _edges = [];

    /// <summary>Notes one edge.</summary>
    /// <param name="row">The row.</param>
    /// <param name="rightColumn">The column to the right of the edge.</param>
    internal void Add(int row, int rightColumn) => _edges.Add((row, rightColumn));

    /// <summary>Whether something runs over an edge.</summary>
    /// <param name="row">The row.</param>
    /// <param name="rightColumn">The column to the right of the edge.</param>
    /// <returns><see langword="true"/> where nothing is drawn.</returns>
    internal bool Contains(int row, int rightColumn) => _edges.Contains((row, rightColumn));
}
