using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Holds what the FS-10 §8 spec adds to the grammar — positional arguments, examples, the required
/// row, the environment pairings, the variable descriptions, the exit-code meanings and the value
/// hints — against FS-10, FS-12 and the parser they describe. <see cref="CliGrammarContractTests"/>
/// holds the commands and the option table against §1 and §2; this class holds the rest of the
/// model the same way, against the documents rather than against itself, so the spec cannot say
/// something the FS does not and cannot describe a parser other than the one that ships.
/// </summary>
public sealed class CliSpecModelContractTests
{
    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";

    /// <summary>An option token in prose or a table cell.</summary>
    private static readonly Regex OptionToken = new(@"--[a-z][a-z0-9-]*", RegexOptions.None);

    /// <summary>A backticked run, whatever is inside it.</summary>
    private static readonly Regex Backticked = new(@"`([^`]+)`", RegexOptions.None);

    /// <summary>A backticked environment variable in FS-12 §5's second column.</summary>
    private static readonly Regex EnvironmentName = new(@"`(RENDLIO_[A-Z_]+)`", RegexOptions.None);

    /// <summary>The first warning code of FS-12 §5's "On breach" column.</summary>
    private static readonly Regex WarningCode = new(@"W\d{4}", RegexOptions.None);

    /// <summary>A specification module named in passing, with the brackets around it when it has them.</summary>
    private static readonly Regex OwningModule = new(@" ?\(FS-\d{2}\)|\bFS-\d{2}\b", RegexOptions.None);

    /// <summary>The positional rows FS-10 §2 and §3 write for each command, in the order typed.</summary>
    /// <remarks>
    /// §2: <c>convert &lt;input&gt; -o &lt;output&gt; [options]</c> — one positional; <c>&lt;output&gt;</c>
    /// is <c>-o</c>'s value. §3: <c>diagnose &lt;input&gt;</c>; <c>fonts list</c> — the one subcommand; <c>version</c> takes none.
    /// </remarks>
    private static readonly Dictionary<string, string[]> DocumentedArguments = new(StringComparer.Ordinal)
    {
        [CliGrammar.Convert] = ["input"],
        [CliGrammar.Diagnose] = ["input"],
        [CliGrammar.Fonts] = ["subcommand"],
        [CliGrammar.Version] = [],
    };

    // ---- arguments ---------------------------------------------------------------------------

    [Fact]
    public void The_argument_rows_are_the_ones_FS10_sections_2_and_3_write()
    {
        foreach (CliCommand command in CliGrammar.CommandTable)
        {
            string[] names = [.. command.PositionalArguments.Select(static argument => argument.Name)];
            names.ShouldBe(DocumentedArguments[command.Name], $"'{command.Name}' does not carry the positional rows FS-10 writes for it.");
        }

        // No command takes an optional positional.
        string[] optional =
        [
            .. CliGrammar.CommandTable
                .SelectMany(static command => command.PositionalArguments)
                .Where(static argument => !argument.Required)
                .Select(static argument => argument.Name),
        ];
        optional.ShouldBeEmpty();
    }

    [Fact]
    public void Every_positional_argument_row_is_written_in_its_commands_usage_line()
    {
        // The usage line keeps FS-10's own spelling — `info | validate <file>` — and the spec needs
        // the same facts one row at a time; this is what keeps the two from naming different things.
        foreach (CliCommand command in CliGrammar.CommandTable)
        {
            foreach (CliArgument argument in command.PositionalArguments)
            {
                argument.Help.ShouldNotBeNullOrWhiteSpace($"{command.Name} <{argument.Name}>");
                argument.ValueHint.ShouldNotBeNullOrWhiteSpace($"{command.Name} <{argument.Name}>");

                if (string.Equals(argument.Name, "subcommand", StringComparison.Ordinal))
                {
                    // A selector spells its words in the usage line, not a placeholder.
                    foreach (string word in argument.ValueHint.Split('|'))
                    {
                        command.Arguments.ShouldContain(word, Case.Sensitive, $"'{command.Name}' usage: {command.Syntax}");
                    }
                }
                else
                {
                    command.Arguments.ShouldContain($"<{argument.Name}>", Case.Sensitive, $"'{command.Name}' usage: {command.Syntax}");
                }
            }
        }
    }

    // ---- examples ----------------------------------------------------------------------------

    [Fact]
    public void The_convert_examples_are_FS10_section_2s_block_verbatim_and_in_order()
    {
        // §2: "Examples (documented verbatim in quickstart):" followed by one fenced block.
        string[] lines = CliTestPaths.Fs10Section(2).Split('\n');
        int marker = Array.FindIndex(lines, static line => line.StartsWith("Examples (documented verbatim", StringComparison.Ordinal));
        Assert.True(marker >= 0, "FS-10 §2 no longer has an 'Examples (documented verbatim …)' block.");
        int open = Array.FindIndex(lines, marker + 1, static line => line.StartsWith("```", StringComparison.Ordinal));
        int close = Array.FindIndex(lines, open + 1, static line => line.StartsWith("```", StringComparison.Ordinal));
        Assert.True(open > marker && close > open, "FS-10 §2's examples block is not fenced.");

        string[] documented = [.. lines[(open + 1)..close].Where(static line => line.Length > 0)];
        documented.Length.ShouldBeGreaterThanOrEqualTo(5, "FS-10 §2 documents five examples.");

        CliCommand convert = CliGrammar.CommandTable.Single(static command => string.Equals(command.Name, CliGrammar.Convert, StringComparison.Ordinal));
        string[] modelled = [.. convert.Examples.Select(static example => example.Command)];

        modelled.ShouldBe(documented, "the convert examples the spec carries are FS-10 §2's block, verbatim and in order.");
        convert.Examples.ShouldAllBe(static example => !string.IsNullOrWhiteSpace(example.Help));
    }

    [Fact]
    public void Every_other_example_is_an_invocation_FS10_section_3_spells()
    {
        string section = CliTestPaths.Fs10Section(3);

        foreach (CliCommand command in CliGrammar.CommandTable.Where(static command => !string.Equals(command.Name, CliGrammar.Convert, StringComparison.Ordinal)))
        {
            foreach (CliExample example in command.Examples)
            {
                section.ShouldContain(
                    $"`{example.Command}`",
                    Case.Sensitive,
                    $"'{command.Name}' documents the example '{example.Command}', which FS-10 §3 does not spell.");
                example.Help.ShouldNotBeNullOrWhiteSpace(example.Command);
            }
        }

        // §3 spells only diagnose's grammar, so it has no example; and the one invocation §1 keeps
        // valid without the product segment is rendered as version's, because that is the command
        // whose banner it prints.
        CliGrammar.CommandTable.Single(static command => string.Equals(command.Name, CliGrammar.Diagnose, StringComparison.Ordinal))
            .Examples.ShouldBeEmpty();
        CliGrammar.CommandTable.Single(static command => string.Equals(command.Name, CliGrammar.Version, StringComparison.Ordinal))
            .Examples.Select(static example => example.Command)
            .ShouldContain($"{CliGrammar.Binary} {CliGrammar.VersionFlag}");
    }

    // ---- the required row --------------------------------------------------------------------

    [Fact]
    public void The_required_row_is_the_output_option_and_the_parser_refuses_convert_without_it()
    {
        // §2 writes the command as `convert <input> -o <output> [options]`: -o is part of the
        // command's shape, every other row is one of the [options].
        CliTestPaths.Fs10Section(2).ShouldContain(
            $"{CliGrammar.Binary} {CliGrammar.ProductSegment} {CliGrammar.Convert} <input> {CliGrammar.ShortOutputOption} <output> [options]",
            Case.Sensitive);

        CliGrammar.ConvertOptionTable
            .Where(static option => option.Required)
            .Select(static option => option.Name)
            .ShouldBe([CliGrammar.OutputOption]);

        foreach (CliCommand command in CliGrammar.CommandTable.Where(static command => !string.Equals(command.Name, CliGrammar.Convert, StringComparison.Ordinal)))
        {
            CliGrammar.OptionTableFor(command.Name).ShouldAllBe(static option => !option.Required, command.Name);
        }

        // And the parser agrees: a convert with an input and no -o is the FS-10 §4 exit-3 refusal
        // that names the output, so the row cannot be required in the spec and optional in argv.
        var run = CliRun.Of(CliGrammar.ProductSegment, CliGrammar.Convert, "book.xlsx");

        run.ExitCode.ShouldBe(3, run.Diagnostics);
        run.Diagnostics.ShouldContain("requires an output", Case.Sensitive);
        run.Diagnostics.ShouldContain(CliGrammar.ShortOutputOption, Case.Sensitive);
    }

    // ---- environment -------------------------------------------------------------------------

    [Fact]
    public void Every_environment_pairing_is_one_FS10_section_7_names_and_every_flagged_variable_is_paired_once()
    {
        string section = CliTestPaths.Fs10Section(7);
        CliOption[] paired = [.. CliGrammar.ConvertOptionTable.Where(static option => option.EnvironmentVariable is not null)];

        foreach (CliOption option in paired)
        {
            CliEnvironment.Names.ShouldContain(
                option.EnvironmentVariable!,
                $"{option.Name} is paired with {option.EnvironmentVariable}, which is not a name this binary recognises (FS-10 §7).");
            section.ShouldContain(
                $"`{option.EnvironmentVariable}`",
                Case.Sensitive,
                $"{option.Name} is paired with {option.EnvironmentVariable}, which FS-10 §7 does not name.");
        }

        // §7's variables that have a §2 flag: the three it spells for flags, and the two FS-12 §5
        // rows whose flags §2 carries. Each is paired with exactly one row.
        string[] flagged =
        [
            CliEnvironment.FontsDirVariable,
            CliEnvironment.CultureVariable,
            CliEnvironment.RecalculateVariable,
            ResourceLimitRegistry.For(LimitKind.Timeout).EnvironmentVariable,
            ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable,
        ];

        string[] variables = [.. paired.Select(static option => option.EnvironmentVariable!).Order(StringComparer.Ordinal)];
        variables.ShouldBe([.. flagged.Order(StringComparer.Ordinal)]);

        // §3's tables reuse §2's row objects, so the pairing travels with the row.
        CliGrammar.OptionTableFor(CliGrammar.Diagnose)
            .Single(static option => string.Equals(option.Name, CliGrammar.CultureOption, StringComparison.Ordinal))
            .EnvironmentVariable.ShouldBe(CliEnvironment.CultureVariable);
    }

    [Fact]
    public void Every_recognised_variable_is_described_in_one_ascii_line_and_nothing_else_is()
    {
        foreach (string name in CliEnvironment.Names)
        {
            string description = CliEnvironment.Describe(name);

            description.ShouldNotBeNullOrWhiteSpace(name);
            description.ShouldNotContain("\n", Case.Sensitive, name);
            description.ShouldNotContain("\r", Case.Sensitive, name);
            description.ShouldAllBe(static character => character < 128, $"{name}: '{description}' is not ASCII.");
        }

        // The same guard `CliEnvironment.Value` applies: a name outside FS-10 §7's list is a defect
        // in this project, not something to describe.
        Should.Throw<ArgumentOutOfRangeException>(static () => CliEnvironment.Describe("RENDLIO_NOT_A_ROW"));
        Should.Throw<ArgumentNullException>(static () => CliEnvironment.Describe(null!));
    }

    [Fact]
    public void Every_limit_variables_description_names_its_FS12_section_5_row_and_code()
    {
        // FS-12 §5 calls itself the single source of truth for every limit, and its table's first
        // column is what an operator looks a variable up by; the description names that row and the
        // code its breach raises, so a reader of the spec lands on the right line of FS-12.
        Dictionary<string, (string Limit, string Warning)> table = Fs12LimitRows();
        table.Count.ShouldBeGreaterThan(15, $"read only {table.Count} limit rows out of FS-12 §5.");

        foreach (LimitDefinition row in ResourceLimitRegistry.All)
        {
            table.TryGetValue(row.EnvironmentVariable, out (string Limit, string Warning) documented).ShouldBeTrue(
                $"FS-12 §5's table has no row for {row.EnvironmentVariable}.");
            documented.Warning.ShouldBe(row.WarningCode, $"{row.EnvironmentVariable}: the registry and FS-12 §5 disagree on the code a breach raises.");

            string description = CliEnvironment.Describe(row.EnvironmentVariable);
            description.Contains(documented.Limit, StringComparison.OrdinalIgnoreCase).ShouldBeTrue(
                $"{row.EnvironmentVariable} is described as '{description}', which does not name FS-12 §5's row '{documented.Limit}'.");
            description.ShouldContain(row.WarningCode, Case.Sensitive, row.EnvironmentVariable);
        }
    }

    // ---- exit codes --------------------------------------------------------------------------

    [Fact]
    public void The_exit_code_meanings_are_the_Meaning_column_of_FS10_section_4()
    {
        var documented = new Dictionary<int, string>();
        foreach (string line in CliTestPaths.Fs10Section(4).Split('\n'))
        {
            string[] cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length == 5 && int.TryParse(cells[1], NumberStyles.None, CultureInfo.InvariantCulture, out int code))
            {
                documented[code] = cells[2];
            }
        }

        int[] codes = [.. documented.Keys.Order()];
        codes.ShouldBe([0, 1, 2, 3, 4, 5], "FS-10 §4's table is the six-code ladder.");

        using var spec = JsonDocument.Parse(CliSpec.Render("0.0.0"));
        var rendered = spec.RootElement.GetProperty("exitCodes").EnumerateArray()
            .ToDictionary(static entry => entry.GetProperty("code").GetInt32(), static entry => entry.GetProperty("meaning").GetString());

        rendered.Count.ShouldBe(documented.Count);
        foreach ((int code, string meaning) in documented)
        {
            rendered.ShouldContainKey(code);
            rendered[code].ShouldBe(meaning, $"exit {code}'s meaning is not FS-10 §4's Meaning cell, verbatim.");
        }

        // The codes themselves are FS-09 §4's ladder, read from the one mapping and not restated.
        foreach (ReportStatus status in Enum.GetValues<ReportStatus>())
        {
            rendered.ShouldContainKey(status.ToExitCode(), status.ToString());
        }
    }

    // ---- rows --------------------------------------------------------------------------------

    [Fact]
    public void Every_row_is_M1_and_the_registry_entry_that_owns_the_surface_agrees()
    {
        foreach (CliCommand command in CliGrammar.CommandTable)
        {
            foreach (CliOption option in CliGrammar.OptionTableFor(command.Name))
            {
                option.Milestone.ShouldBe("M1", $"{command.Name} {option.Name}");
            }
        }

        string entry = File.ReadAllLines(Path.Combine(CliTestPaths.Root, "spec", "features.yaml"), Encoding.UTF8)
            .Single(static line => line.Contains("id: F-PARSE-cli-convert,", StringComparison.Ordinal));

        entry.ShouldContain("milestone: M1", Case.Sensitive);
        entry.ShouldContain("PARSE/cli-spec-snapshot", Case.Sensitive, "the snapshot fixture is registered under the feature that owns the surface.");
    }

    [Fact]
    public void The_value_hint_is_the_usage_lines_placeholder()
    {
        CliOption[] options =
        [
            .. CliGrammar.CommandTable
                .SelectMany(static command => CliGrammar.OptionTableFor(command.Name))
                .Distinct(),
        ];
        options.Length.ShouldBeGreaterThan(20);

        foreach (CliOption option in options)
        {
            option.Syntax.ShouldBe(option.ValueHint is null ? option.Name : $"{option.Name} <{option.ValueHint}>", option.Name);
            (option.Value == OptionValue.None).ShouldBe(option.ValueHint is null, option.Name);

            if (option.Value == OptionValue.Choice)
            {
                option.ValueHint.ShouldBe(string.Join('|', option.Choices), option.Name);
            }
        }

        // The placeholders FS-10 §2 itself uses for the two rows it spells with one.
        CliGrammar.ConvertOptionTable.Single(static option => string.Equals(option.Name, CliGrammar.OutputOption, StringComparison.Ordinal))
            .ValueHint.ShouldBe("path");
        CliGrammar.ConvertOptionTable.Single(static option => string.Equals(option.Name, "--reference-date", StringComparison.Ordinal))
            .ValueHint.ShouldBe("yyyy-mm-dd");
    }

    [Fact]
    public void Every_string_the_spec_renders_is_ascii_at_its_source()
    {
        // The emitter escapes anything non-ASCII, so the file would still be ASCII; this is the
        // stronger claim that nothing needs escaping, which is what keeps the rendering readable as a
        // diff and identical on a console in any code page (RE-281).
        foreach (CliCommand command in CliGrammar.CommandTable)
        {
            Ascii(command.Name, command.Help, command.Arguments);

            foreach (CliArgument argument in command.PositionalArguments)
            {
                Ascii(argument.Name, argument.ValueHint, argument.Help);
            }

            foreach (CliExample example in command.Examples)
            {
                Ascii(example.Command, example.Help);
            }

            foreach (CliOption option in CliGrammar.OptionTableFor(command.Name))
            {
                Ascii(option.Name, option.ShortName ?? string.Empty, option.ValueHint ?? string.Empty, option.Default ?? string.Empty, option.Help, option.Milestone);
            }
        }

        foreach (string name in CliEnvironment.Names)
        {
            Ascii(name, CliEnvironment.Describe(name));
        }
    }

    // ---- the rendering -----------------------------------------------------------------------

    [Fact]
    public void The_rendering_is_a_pure_function_of_the_grammar_and_the_version()
    {
        string first = CliSpec.Render("1.2.3");

        CliSpec.Render("1.2.3").ShouldBe(first);
        InHostileCulture(static () => CliSpec.Render("1.2.3")).ShouldBe(first, "the rendering changed with the host culture.");

        first.ShouldContain("\"version\": \"1.2.3\"", Case.Sensitive);
        CliSpec.Render("9.9.9").Replace("\"version\": \"9.9.9\"", "\"version\": \"1.2.3\"", StringComparison.Ordinal)
            .ShouldBe(first, "the version is the one value in the document that is the build's rather than the grammar's.");

        first.ShouldEndWith("\n");
        first.ShouldNotEndWith("\n\n");
        first.ShouldNotContain("\r", Case.Sensitive);
        first.ShouldAllBe(static character => character < 128);
        OwningModule.IsMatch(first).ShouldBeFalse("users read this document and the help text, so neither names a specification module.");
        first.ShouldStartWith("{\n  \"schemaVersion\": " + CliSpec.SchemaVersion.ToString(CultureInfo.InvariantCulture) + ",\n");

        CliSpec.Utf8Bytes("1.2.3").ShouldBe(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(first));
        CliSpec.Render().ShouldBe(CliSpec.Render(RendlioBuild.Version));
        CliSpec.Utf8Bytes().ShouldBe(CliSpec.Utf8Bytes(RendlioBuild.Version));

        Should.Throw<ArgumentNullException>(static () => CliSpec.Render(null!));
        Should.Throw<ArgumentException>(static () => CliSpec.Render(" "));
        Should.Throw<ArgumentException>(static () => CliSpec.Utf8Bytes(string.Empty));
    }

    [Fact]
    public void Every_option_row_carries_the_nine_fields_of_the_schema_and_no_key_is_ever_omitted()
    {
        // ops FS-17 §8.2 gives an option nine fields; "not in force" is an explicit null rather than
        // an absent key, so two rows are diffable and a consumer never distinguishes absent from unset.
        string[] fields = ["long", "short", "valueHint", "envVar", "default", "required", "repeatable", "milestone", "description"];
        string[] argumentFields = ["name", "valueHint", "required", "description"];
        string[] exampleFields = ["command", "description"];
        string[] commandFields = ["name", "summary", "arguments", "options", "examples"];
        string[] rootFields = ["schemaVersion", "binary", "family", "version", "globalOptions", "environmentVariables", "exitCodes", "commands"];

        using var spec = JsonDocument.Parse(CliSpec.Render("0.0.0"));
        JsonElement root = spec.RootElement;

        Keys(root).ShouldBe(rootFields);
        root.GetProperty("globalOptions").GetArrayLength().ShouldBe(0, "FS-10 §1 gives no option that every command accepts.");

        foreach (JsonElement command in root.GetProperty("commands").EnumerateArray())
        {
            Keys(command).ShouldBe(commandFields, command.GetProperty("name").GetString());

            foreach (JsonElement option in command.GetProperty("options").EnumerateArray())
            {
                Keys(option).ShouldBe(fields, option.GetProperty("long").GetString());
            }

            foreach (JsonElement argument in command.GetProperty("arguments").EnumerateArray())
            {
                Keys(argument).ShouldBe(argumentFields, argument.GetProperty("name").GetString());
            }

            foreach (JsonElement example in command.GetProperty("examples").EnumerateArray())
            {
                Keys(example).ShouldBe(exampleFields, example.GetProperty("command").GetString());
            }
        }

        foreach (JsonElement variable in root.GetProperty("environmentVariables").EnumerateArray())
        {
            Keys(variable).ShouldBe(["name", "description"]);
        }

        foreach (JsonElement exit in root.GetProperty("exitCodes").EnumerateArray())
        {
            Keys(exit).ShouldBe(["code", "meaning"]);
        }

        // Every recognised variable, in FS-10 §7's order, and nothing else.
        string[] variables = [.. root.GetProperty("environmentVariables").EnumerateArray().Select(static entry => entry.GetProperty("name").GetString()!)];
        variables.ShouldBe([.. CliEnvironment.Names]);
    }

    [Fact]
    public void Every_rendered_field_is_the_grammar_rows_own_value()
    {
        // The snapshot pins the bytes; this pins the mapping. A renderer that wrote one row's field
        // from another's — a default where the value hint goes, a summary taken from the wrong
        // command — would move the snapshot once, be regenerated with the mistake in it, and stay
        // green from then on. So every field is read back out of the document and compared with the
        // grammar row it was rendered from, in the grammar's own order.
        const string version = "3.2.1";
        using var spec = JsonDocument.Parse(CliSpec.Render(version));
        JsonElement root = spec.RootElement;

        root.GetProperty("schemaVersion").GetInt32().ShouldBe(CliSpec.SchemaVersion);
        root.GetProperty("binary").GetString().ShouldBe(CliGrammar.Binary);
        root.GetProperty("family").GetProperty("product").GetString().ShouldBe(CliGrammar.ProductSegment);
        root.GetProperty("family").GetProperty("commandPrefix").GetString().ShouldBe($"{CliGrammar.Binary} {CliGrammar.ProductSegment}");
        root.GetProperty("version").GetString().ShouldBe(version);

        JsonElement[] variables = [.. root.GetProperty("environmentVariables").EnumerateArray()];
        variables.Length.ShouldBe(CliEnvironment.Names.Count);
        for (int index = 0; index < variables.Length; index++)
        {
            string name = CliEnvironment.Names[index];
            variables[index].GetProperty("name").GetString().ShouldBe(name);
            variables[index].GetProperty("description").GetString().ShouldBe(CliEnvironment.Describe(name), name);
        }

        int[] codes = [.. root.GetProperty("exitCodes").EnumerateArray().Select(static exit => exit.GetProperty("code").GetInt32())];
        codes.ShouldBe(
            [.. Enum.GetValues<ReportStatus>().Select(static status => status.ToExitCode()).Order()],
            "one row per FS-09 §4 status, ascending by code, and the code is the ladder's.");

        JsonElement[] commands = [.. root.GetProperty("commands").EnumerateArray()];
        commands.Length.ShouldBe(CliGrammar.CommandTable.Count);
        for (int index = 0; index < commands.Length; index++)
        {
            CliCommand command = CliGrammar.CommandTable[index];
            JsonElement rendered = commands[index];

            rendered.GetProperty("name").GetString().ShouldBe(command.Name);
            rendered.GetProperty("summary").GetString().ShouldBe(command.Help, command.Name);

            JsonElement[] arguments = [.. rendered.GetProperty("arguments").EnumerateArray()];
            arguments.Length.ShouldBe(command.PositionalArguments.Count, command.Name);
            for (int at = 0; at < arguments.Length; at++)
            {
                CliArgument argument = command.PositionalArguments[at];
                string row = $"{command.Name} <{argument.Name}>";
                arguments[at].GetProperty("name").GetString().ShouldBe(argument.Name, row);
                arguments[at].GetProperty("valueHint").GetString().ShouldBe(argument.ValueHint, row);
                arguments[at].GetProperty("required").GetBoolean().ShouldBe(argument.Required, row);
                arguments[at].GetProperty("description").GetString().ShouldBe(argument.Help, row);
            }

            IReadOnlyList<CliOption> table = CliGrammar.OptionTableFor(command.Name);
            JsonElement[] options = [.. rendered.GetProperty("options").EnumerateArray()];
            options.Length.ShouldBe(table.Count, command.Name);
            for (int at = 0; at < options.Length; at++)
            {
                CliOption option = table[at];
                string row = $"{command.Name} {option.Name}";
                options[at].GetProperty("long").GetString().ShouldBe(option.Name, row);
                options[at].GetProperty("short").GetString().ShouldBe(option.ShortName, row);
                options[at].GetProperty("valueHint").GetString().ShouldBe(option.ValueHint, row);
                options[at].GetProperty("envVar").GetString().ShouldBe(option.EnvironmentVariable, row);
                options[at].GetProperty("default").GetString().ShouldBe(option.Default, row);
                options[at].GetProperty("required").GetBoolean().ShouldBe(option.Required, row);
                options[at].GetProperty("repeatable").GetBoolean().ShouldBe(option.Repeatable, row);
                options[at].GetProperty("milestone").GetString().ShouldBe(option.Milestone, row);
                options[at].GetProperty("description").GetString().ShouldBe(option.Help, row);
            }

            JsonElement[] examples = [.. rendered.GetProperty("examples").EnumerateArray()];
            examples.Length.ShouldBe(command.Examples.Count, command.Name);
            for (int at = 0; at < examples.Length; at++)
            {
                CliExample example = command.Examples[at];
                examples[at].GetProperty("command").GetString().ShouldBe(example.Command, command.Name);
                examples[at].GetProperty("description").GetString().ShouldBe(example.Help, example.Command);
            }
        }

        // Self-check: the loops above compared something — twenty-plus option rows across the five
        // commands, or this is not the grammar's rendering.
        commands.Sum(static command => command.GetProperty("options").GetArrayLength()).ShouldBeGreaterThan(20);
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static string[] Keys(JsonElement element) => [.. element.EnumerateObject().Select(static property => property.Name)];

    private static void Ascii(params string[] values)
    {
        foreach (string value in values)
        {
            value.ShouldAllBe(static character => character < 128, $"'{value}' is not ASCII.");
        }
    }

    /// <summary>
    /// FS-12 §5's limit table: environment variable → (the Limit column as printed, backticks off
    /// and the one non-ASCII sign folded, and the first warning code of the On-breach column).
    /// </summary>
    private static Dictionary<string, (string Limit, string Warning)> Fs12LimitRows()
    {
        var rows = new Dictionary<string, (string Limit, string Warning)>(StringComparer.Ordinal);
        foreach (string line in FsSection(Fs12, 5).Split('\n'))
        {
            string[] cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length != 7)
            {
                continue;
            }

            Match name = EnvironmentName.Match(cells[2]);
            Match warning = WarningCode.Match(cells[5]);
            if (!name.Success || !warning.Success)
            {
                continue;
            }

            // The spec is ASCII by construction, so FS-12's `×` is compared as the `x` the
            // description prints, a code span's backticks are not part of the limit's name, and the
            // module that owns a row is a note for readers of the FS and not for users.
            string limit = cells[1]
                .Replace("`", string.Empty, StringComparison.Ordinal)
                .Replace("×", "x", StringComparison.Ordinal);
            limit = OwningModule.Replace(limit, string.Empty);
            rows.TryAdd(name.Groups[1].Value, (limit, warning.Value));
        }

        return rows;
    }

    /// <summary>The body of a top-level <c>## N.</c> section of an FS module, LF-joined.</summary>
    private static string FsSection(string relativePath, int number)
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(CliTestPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)),
            Encoding.UTF8);
        string opening = $"## {number}.";

        int start = Array.FindIndex(lines, line => line.StartsWith(opening, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{opening}' heading in {relativePath}.");
        int end = Array.FindIndex(lines, start + 1, static line => line.StartsWith("## ", StringComparison.Ordinal));

        return string.Join('\n', lines[(start + 1)..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>
    /// Runs a body under a culture with a comma decimal separator, a dot group separator and a
    /// foreign negative sign — the technique <c>HumanSummaryTests</c> uses, and hostile in exactly
    /// the ways a number rendered through the current culture would show.
    /// </summary>
    private static string InHostileCulture(Func<string> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-check: if the culture ever stops being hostile the assertion becomes a no-op.
            1234.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1234,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
