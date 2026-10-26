// The whole of the executable. FS-00 §4 calls Rendlio.Cli "a thin shell over Rendlio.Engine", and
// this file is the thinnest part of it: argv in, exit code out, and stderr as the one writer —
// FS-10 §1 reserves stdout for document bytes under `-o -`, so nothing here may write there.
//
// The routing lives in RendlioCli.Run rather than here because top-level statements compile into a
// generated entry point no test can call, and the FS-10 §1 grammar and the FS-10 §4 usage errors are
// exactly what has to be asserted.
using Rendlio.Cli;

return RendlioCli.Run(args, Console.Error);
