using JC.CLI.Services;

return new DocsCommand(Directory.GetCurrentDirectory(), Console.Out, Console.Error).Run(args);
