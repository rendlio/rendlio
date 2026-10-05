namespace Rendlio.Tools.Fs12Probe;

/// <summary>
/// Entry point of the FS-12 open-decision measurement harness. One verb per open decision;
/// each writes a Markdown report to stdout for pasting into the decision record.
/// </summary>
internal static class Program
{
    private const string Usage = """
        usage: fs12-probe <verb>

          memory           OPEN-1  — sample every candidate memory-measurement rule across a
                                     90 MP decode buffer and a 10M-cell retained model.
          zip-corruption   OPEN-7  — sweep deterministic corruptions over real containers and
                                     bucket the guarded walk's outcome by warning code.
        """;

    internal static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length != 1)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        switch (args[0])
        {
            case "memory":
                MemoryProbe.Run();
                return 0;

            case "zip-corruption":
                return ZipCorruptionProbe.Run();

            default:
                Console.Error.WriteLine($"unknown verb '{args[0]}'");
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }
}
