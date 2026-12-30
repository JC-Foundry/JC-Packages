using JC.CLI.Services;

const string usage = """
    Usage: dotnet jc <command> [options]

    Commands:
      docs      Keep the guides for the restored JC packages in the application
      update    Update the JC packages

    Run 'dotnet jc <command> --help' for the options.
    """;

var root = Directory.GetCurrentDirectory();
switch (args.FirstOrDefault())
{
    case "docs":
        return new DocsCommand(root, Console.Out, Console.Error).Run(args);
    case "update":
        return await new UpdateCommand(root, Console.Out, Console.Error).Run(args);
    case "--help" or "-h":
        Console.WriteLine(usage);
        return DocsCommand.Success;
    default:
        Console.Error.WriteLine(usage);
        return DocsCommand.Failure;
}
