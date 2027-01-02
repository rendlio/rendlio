using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Rendlio.Sheets.Tests;

/// <summary>
/// FS-12 §2, T19: no table of the engine has a <see langword="double"/> or a <see langword="long"/> for a key, alone or in
/// a tuple. .NET's hash of both is their two halves exclusive-or, so that a file can choose numbers that all have one.
/// </summary>
/// <remarks>
/// Read from the library itself, which holds the whole engine: every table it makes and every grouping it asks for is
/// named there with its types. A record as a key is not looked into.
/// </remarks>
public sealed class TableKeyTests
{
    private static readonly Type[] Halved = [typeof(double), typeof(float), typeof(decimal), typeof(long), typeof(ulong)];

    /// <summary>The widths of Excel's own fonts by their size: no number of a file is ever put into that one.</summary>
    private static readonly string[] OfOurOwn = ["Dictionary<Double,String>", "FrozenDictionary<Double,String>"];

    [Fact]
    public void No_table_is_kept_by_the_bare_numbers_of_a_file()
    {
        Assembly library = typeof(SheetsConverter).Assembly;
        (Type Key, string Name)[] tables = [.. Tables(library), .. Groupings(library)];

        // The ones that were measured are among them, so the search finds what it looks for.
        tables.ShouldContain(static table => table.Key.Name == "NumberKey" && table.Name.StartsWith("Dictionary<", StringComparison.Ordinal));
        tables.ShouldContain(static table => table.Key.Name == "NumberKey" && table.Name.StartsWith("GroupBy<", StringComparison.Ordinal));
        tables.Where(static table => Holds(table.Key)).Select(static table => table.Name).Distinct().ShouldBe(OfOurOwn, ignoreOrder: true);
    }

    private static bool Holds(Type key) => Halved.Contains(Nullable.GetUnderlyingType(key) ?? key)
        || (key.IsGenericType && key.Name.StartsWith("ValueTuple`", StringComparison.Ordinal) && key.GenericTypeArguments.Any(Holds));

    /// <summary>The dictionaries and sets that the code or a field names.</summary>
    private static IEnumerable<(Type Key, string Name)> Tables(Assembly library)
    {
        foreach (Type type in Each(library, TableIndex.TypeSpec, static (module, token) => module.ResolveType(token)))
        {
            if (type.IsGenericType
                && type.Namespace is "System.Collections.Generic" or "System.Collections.Frozen" or "System.Collections.Concurrent"
                && (type.Name.Contains("Dictionary`", StringComparison.Ordinal) || type.Name.Contains("Set`", StringComparison.Ordinal))
                && !type.Name.StartsWith("Sorted", StringComparison.Ordinal))
            {
                yield return (type.GenericTypeArguments[0], Named(type.Name, type.GenericTypeArguments));
            }
        }
    }

    /// <summary>What is asked of <see cref="Enumerable"/> and makes a table to answer: by the key where there is one.</summary>
    private static IEnumerable<(Type Key, string Name)> Groupings(Assembly library)
    {
        foreach (MethodBase method in Each(library, TableIndex.MethodSpec, static (module, token) => module.ResolveMethod(token)!))
        {
            if (method.DeclaringType != typeof(Enumerable))
            {
                continue;
            }

            Type[] types = method.GetGenericArguments();
            if (method.Name is "Distinct" or "ToHashSet" or "Union" or "Intersect" or "Except")
            {
                yield return (types[0], Named(method.Name, types));
            }
            else if (method.Name is "ToDictionary" or "ToLookup" or "GroupBy" or "DistinctBy" or "UnionBy" or "IntersectBy" or "ExceptBy" or "CountBy")
            {
                yield return (types[1], Named(method.Name, types));
            }
        }
    }

    private static string Named(string name, Type[] types) => $"{name.Split('`')[0]}<{string.Join(',', types.Select(static type => type.Name))}>";

    private static List<T> Each<T>(Assembly library, TableIndex table, Func<Module, int, T> resolve)
    {
        List<T> all = [];
        using var file = new PEReader(File.OpenRead(library.Location));
        int rows = file.GetMetadataReader().GetTableRowCount(table);
        for (int row = 1; row <= rows; row++)
        {
            try
            {
                all.Add(resolve(library.ManifestModule, ((int)table << 24) | row));
            }
            catch (Exception error) when (error is BadImageFormatException or ArgumentException)
            {
                // Within a generic type or method, whose own parameters it names: what they are is not known here.
            }
        }

        return all;
    }
}
